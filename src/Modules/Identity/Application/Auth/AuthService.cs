using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderManagement.Common.Application;
using OrderManagement.Common.Application.Security;
using OrderManagement.Contracts.Auth;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.Identity.Application.Users;
using OrderManagement.Identity.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Exceptions;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Identity.Application.Auth;

/// <summary>Sign-in, token rotation and the caller's own account actions.</summary>
public sealed partial class AuthService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    OneTimeTokenService oneTimeTokens,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IOptions<AuthOptions> authOptions,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider clock,
    ILogger<AuthService> logger)
{
    private const string InvalidCredentialsMessage = "Email or password is incorrect.";

    public async Task<AuthResponse> LoginAsync(LoginRequest request, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var email = NormalizeLoosely(request.Email);
        var user = await users.FindByEmailAsync(email, cancellationToken);

        // Verified even for unknown users, so response time does not reveal which emails exist.
        var passwordMatches = passwordHasher.Verify(user?.PasswordHash, request.Password);
        if (user is null)
        {
            LogLoginFailed(TokenGenerator.Hash(email)[..16]);
            throw InvalidCredentials();
        }

        if (!passwordMatches)
        {
            var state = await users.RecordFailedLoginAsync(
                user.Id, authOptions.Value.MaxFailedLogins, TimeSpan.FromMinutes(authOptions.Value.LockoutMinutes), now, cancellationToken);
            LogLoginFailed(TokenGenerator.Hash(email)[..16]);
            if (state.LockoutUntil > now)
            {
                LogAccountLocked(user.Id);
                throw new AccountLockedException(state.LockoutUntil.Value - now);
            }

            throw InvalidCredentials();
        }

        if (user.LockoutUntil > now)
        {
            throw new AccountLockedException(user.LockoutUntil.Value - now);
        }

        if (!user.IsActive)
        {
            throw InvalidCredentials();
        }

        user.RecordSuccessfulLogin(now);
        var response = await IssueTokensAsync(user.Id, Guid.NewGuid(), Guid.CreateVersion7(now), client, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        LogLoginSucceeded(user.Id);
        return response;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var user = User.Create(request.Email, request.FullName, now);
        if (await users.EmailExistsAsync(user.Email, exceptUserId: null, cancellationToken))
        {
            throw new DuplicateResourceException("An account with this email already exists.");
        }

        // Self-registration can only ever produce a Customer; the role is not taken from the request.
        user.ReplaceRoles([SystemRoles.CustomerId], assignedBy: null, now);
        user.SetPassword(passwordHasher.Hash(request.Password), now);
        users.Add(user);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await unitOfWork.SaveChangesAsync(ct);
                var response = await IssueTokensAsync(user.Id, Guid.NewGuid(), Guid.CreateVersion7(now), client, now, ct);
                await unitOfWork.SaveChangesAsync(ct);
                return response;
            },
            cancellationToken);
    }

    public async Task<AuthResponse> RefreshAsync(string? refreshToken, ClientInfo client, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw InvalidRefreshToken();
        }

        var now = clock.GetUtcNow();
        var hash = TokenGenerator.Hash(refreshToken);

        // Rejections are decided inside the transaction but thrown after it, so their side effects
        // (revoking a stolen family) are committed rather than rolled back with the exception.
        var (response, rejection) = await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var replacementId = Guid.CreateVersion7(now);
                var consumed = await refreshTokens.TryConsumeAsync(hash, replacementId, now, ct);
                if (consumed is null)
                {
                    return ((AuthResponse?)null, await RejectRefreshAsync(hash, now, ct));
                }

                var state = await users.GetSecurityStateAsync(consumed.UserId, ct);
                if (state is not { IsActive: true })
                {
                    await refreshTokens.RevokeFamilyAsync(consumed.UserId, consumed.FamilyId, now, ct);
                    return (null, ErrorCodes.InvalidRefreshToken);
                }

                var issued = await IssueTokensAsync(consumed.UserId, consumed.FamilyId, replacementId, client, now, ct);
                await unitOfWork.SaveChangesAsync(ct);
                LogTokenRefreshed(consumed.UserId);
                return (issued, (string?)null);
            },
            cancellationToken);

        return response ?? throw (string.Equals(rejection, ErrorCodes.RefreshTokenAlreadyUsed, StringComparison.Ordinal)
            ? new AuthenticationFailedException(ErrorCodes.RefreshTokenAlreadyUsed, "This refresh token was just used. Use the newest token.")
            : InvalidRefreshToken());
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var familyId = currentUser.SessionId;
        if (!string.IsNullOrWhiteSpace(refreshToken)
            && await refreshTokens.FindByHashAsync(TokenGenerator.Hash(refreshToken), cancellationToken) is { } token
            && token.UserId == currentUser.Id)
        {
            familyId = token.FamilyId;
        }

        if (familyId is not null)
        {
            await refreshTokens.RevokeFamilyAsync(currentUser.Id, familyId.Value, now, cancellationToken);
        }
    }

    public Task LogoutAllAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await refreshTokens.RevokeAllForUserAsync(currentUser.Id, exceptFamilyId: null, now, ct);
                await users.InvalidateTokensAsync(currentUser.Id, now, ct);
                return true;
            },
            cancellationToken);
    }

    public async Task<CurrentUserResponse> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        var profile = await users.GetAccessProfileAsync(currentUser.Id, cancellationToken) ?? throw Unauthenticated();
        return ToResponse(profile);
    }

    public Task<IReadOnlyList<SessionResponse>> ListSessionsAsync(CancellationToken cancellationToken) =>
        refreshTokens.ListActiveAsync(currentUser.Id, currentUser.SessionId, clock.GetUtcNow(), cancellationToken);

    public async Task RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (await refreshTokens.RevokeFamilyAsync(currentUser.Id, sessionId, clock.GetUtcNow(), cancellationToken) == 0)
        {
            throw new NotFoundException(ErrorCodes.SessionNotFound, "Session", sessionId);
        }
    }

    public Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var user = await users.FindAsync(currentUser.Id, ct) ?? throw Unauthenticated();
                if (!passwordHasher.Verify(user.PasswordHash, request.CurrentPassword))
                {
                    throw new BusinessRuleException(ErrorCodes.WrongPassword, "The current password is incorrect.");
                }

                // Every other session ends; this one continues by refreshing with its still-valid refresh token.
                user.SetPassword(passwordHasher.Hash(request.NewPassword), now);
                await refreshTokens.RevokeAllForUserAsync(user.Id, currentUser.SessionId, now, ct);
                await unitOfWork.SaveChangesAsync(ct);
                LogPasswordChanged(user.Id);
                return true;
            },
            cancellationToken);
    }

    public Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SetPasswordWithTokenAsync(request.Token, OneTimeTokenPurpose.PasswordReset, request.NewPassword, cancellationToken);
    }

    public Task ActivateAsync(ActivateAccountRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SetPasswordWithTokenAsync(request.Token, OneTimeTokenPurpose.Activation, request.Password, cancellationToken);
    }

    private static CurrentUserResponse ToResponse(AccessProfile profile) =>
        new(profile.User.Id, profile.User.Email, profile.User.FullName, profile.Roles, profile.Permissions);

    private static string NormalizeLoosely(string email)
    {
#pragma warning disable CA1308 // Emails are stored in lower case.
        return (email ?? string.Empty).Trim().ToLowerInvariant();
#pragma warning restore CA1308
    }

    private static AuthenticationFailedException InvalidCredentials() => new(ErrorCodes.InvalidCredentials, InvalidCredentialsMessage);

    private static AuthenticationFailedException InvalidRefreshToken() => new(ErrorCodes.InvalidRefreshToken, "The refresh token is invalid or expired. Sign in again.");

    private static AuthenticationFailedException Unauthenticated() => new(ErrorCodes.Unauthenticated, "Sign in to continue.");

    private async Task SetPasswordWithTokenAsync(string token, OneTimeTokenPurpose purpose, string newPassword, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var userId = await oneTimeTokens.ConsumeAsync(token, purpose, ct);
                var user = await users.FindAsync(userId, ct)
                    ?? throw new AuthenticationFailedException(ErrorCodes.InvalidToken, "The token is invalid, expired or already used.");
                user.SetPassword(passwordHasher.Hash(newPassword), now);
                await refreshTokens.RevokeAllForUserAsync(user.Id, exceptFamilyId: null, now, ct);
                await unitOfWork.SaveChangesAsync(ct);
                LogPasswordChanged(user.Id);
                return true;
            },
            cancellationToken);
    }

    private async Task<string> RejectRefreshAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var existing = await refreshTokens.FindByHashAsync(tokenHash, cancellationToken);
        if (existing?.RevokedAt is not { } revokedAt || existing.ReplacedById is null)
        {
            return ErrorCodes.InvalidRefreshToken; // unknown, expired, or ended by logout: nothing was stolen
        }

        var grace = TimeSpan.FromSeconds(authOptions.Value.RefreshReuseGraceSeconds);
        if (now - revokedAt <= grace)
        {
            return ErrorCodes.RefreshTokenAlreadyUsed; // two tabs or a double click, not an attack
        }

        // A used token coming back later means someone else holds a copy: end the whole session chain.
        await refreshTokens.RevokeFamilyAsync(existing.UserId, existing.FamilyId, now, cancellationToken);
        await users.InvalidateTokensAsync(existing.UserId, now, cancellationToken);
        LogRefreshTokenReuseDetected(existing.UserId, existing.FamilyId);
        return ErrorCodes.InvalidRefreshToken;
    }

    private async Task<AuthResponse> IssueTokensAsync(Guid userId, Guid familyId, Guid refreshTokenId, ClientInfo client, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var profile = await users.GetAccessProfileAsync(userId, cancellationToken) ?? throw Unauthenticated();
        var accessToken = tokenService.CreateAccessToken(profile, familyId);
        var refreshToken = TokenGenerator.NewToken();
        var entity = new RefreshToken
        {
            Id = refreshTokenId,
            UserId = userId,
            FamilyId = familyId,
            TokenHash = TokenGenerator.Hash(refreshToken),
            ExpiresAt = now.AddDays(jwtOptions.Value.RefreshTokenDays),
            CreatedAt = now,
            CreatedIp = client.IpAddress,
            UserAgent = client.UserAgent is { Length: > 300 } ua ? ua[..300] : client.UserAgent,
        };
        refreshTokens.Add(entity);

        return new AuthResponse(
            accessToken.Value, "Bearer", (int)(accessToken.ExpiresAt - now).TotalSeconds, refreshToken, entity.ExpiresAt, ToResponse(profile));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "LoginSucceeded {UserId}")]
    private partial void LogLoginSucceeded(Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "LoginFailed {EmailHash}")]
    private partial void LogLoginFailed(string emailHash);

    [LoggerMessage(Level = LogLevel.Warning, Message = "AccountLocked {UserId}")]
    private partial void LogAccountLocked(Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "TokenRefreshed {UserId}")]
    private partial void LogTokenRefreshed(Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "RefreshTokenReuseDetected {UserId} {FamilyId}")]
    private partial void LogRefreshTokenReuseDetected(Guid userId, Guid familyId);

    [LoggerMessage(Level = LogLevel.Information, Message = "PasswordChanged {UserId}")]
    private partial void LogPasswordChanged(Guid userId);
}
