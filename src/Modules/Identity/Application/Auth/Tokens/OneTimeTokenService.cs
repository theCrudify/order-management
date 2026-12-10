using Microsoft.Extensions.Options;
using OrderManagement.Contracts.Users;
using OrderManagement.Identity.Domain;
using OrderManagement.SharedKernel;

namespace OrderManagement.Identity.Application.Auth.Tokens;

/// <summary>Issues and redeems single-use tokens for password reset and account activation.</summary>
public sealed class OneTimeTokenService(IOneTimeTokenRepository tokens, IOptions<AuthOptions> options, TimeProvider clock)
{
    /// <summary>Creates a token and cancels older ones of the same purpose. The caller saves the unit of work.</summary>
    public async Task<OneTimeTokenResponse> IssueAsync(Guid userId, OneTimeTokenPurpose purpose, Guid? createdBy, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await tokens.InvalidateAsync(userId, purpose, now, cancellationToken);

        var lifetime = purpose == OneTimeTokenPurpose.Activation
            ? TimeSpan.FromHours(options.Value.ActivationHours)
            : TimeSpan.FromMinutes(options.Value.PasswordResetMinutes);
        var token = TokenGenerator.NewToken();
        var entity = new OneTimeToken
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            Purpose = purpose,
            TokenHash = TokenGenerator.Hash(token),
            ExpiresAt = now + lifetime,
            CreatedByUserId = createdBy,
            CreatedAt = now,
        };
        tokens.Add(entity);
        return new OneTimeTokenResponse(token, entity.ExpiresAt, purpose.ToString());
    }

    /// <summary>Redeems a token exactly once and returns the user it belongs to.</summary>
    public async Task<Guid> ConsumeAsync(string token, OneTimeTokenPurpose purpose, CancellationToken cancellationToken)
    {
        return await tokens.TryConsumeAsync(TokenGenerator.Hash(token), purpose, clock.GetUtcNow(), cancellationToken)
            ?? throw new AuthenticationFailedException(ErrorCodes.InvalidToken, "The token is invalid, expired or already used.");
    }
}
