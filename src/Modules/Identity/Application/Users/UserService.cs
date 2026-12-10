using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Logging;
using OrderManagement.Common.Application;
using OrderManagement.Common.Application.Security;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Users;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.Identity.Application.Roles;
using OrderManagement.Identity.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Exceptions;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Identity.Application.Users;

/// <summary>User administration: accounts, role assignment and activation state.</summary>
public sealed partial class UserService(
    IUserRepository users,
    IRoleRepository roles,
    IRefreshTokenRepository refreshTokens,
    OneTimeTokenService oneTimeTokens,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<UserService> logger)
{
    public async Task<PagedResponse<UserResponse>> SearchAsync(UserQueryParameters query, CancellationToken cancellationToken)
    {
        var page = await users.SearchAsync(query, cancellationToken);
        return new PagedResponse<UserResponse>(page.Items, page.Page, page.PageSize, page.TotalCount, page.TotalPages);
    }

    public async Task<UserResponse> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await users.GetResponseAsync(id, cancellationToken) ?? throw NotFound(id);

    /// <summary>Creates an account without a password and returns the activation token to hand to the user.</summary>
    public async Task<CreateUserResponse> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var user = User.Create(request.Email, request.FullName, now);
        await EnsureEmailIsFreeAsync(user.Email, exceptUserId: null, cancellationToken);
        await EnsureCanGrantAsync(request.RoleIds, cancellationToken);

        user.ReplaceRoles(request.RoleIds, currentUser.Id, now);
        users.Add(user);
        var token = await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await unitOfWork.SaveChangesAsync(ct);
                var issued = await oneTimeTokens.IssueAsync(user.Id, OneTimeTokenPurpose.Activation, currentUser.Id, ct);
                await unitOfWork.SaveChangesAsync(ct);
                return issued;
            },
            cancellationToken);

        return new CreateUserResponse(await GetAsync(user.Id, cancellationToken), token);
    }

    public async Task<UserResponse> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await users.FindAsync(id, cancellationToken) ?? throw NotFound(id);
        await EnsureEmailIsFreeAsync(User.NormalizeEmail(request.Email), id, cancellationToken);

        user.UpdateProfile(request.Email, request.FullName, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<UserResponse> SetRolesAsync(Guid id, SetUserRolesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsureCanGrantAsync(request.RoleIds, cancellationToken);
        var now = clock.GetUtcNow();

        await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var user = await users.FindAsync(id, ct) ?? throw NotFound(id);
                var losesSuperAdmin = user.Roles.Any(r => r.RoleId == SystemRoles.SuperAdminId) && !request.RoleIds.Contains(SystemRoles.SuperAdminId);
                if (losesSuperAdmin)
                {
                    await EnsureNotLastSuperAdminAsync(id, ct);
                }

                user.ReplaceRoles(request.RoleIds, currentUser.Id, now);
                await unitOfWork.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken);

        LogUserRolesChanged(id, currentUser.Id);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<UserResponse> SetActiveAsync(Guid id, bool isActive, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (!isActive)
                {
                    // Checked under a row lock: two admins deactivating each other cannot both pass.
                    await EnsureNotLastSuperAdminAsync(id, ct);
                }

                var user = await users.FindAsync(id, ct) ?? throw NotFound(id);
                user.SetActive(isActive, now);
                if (!isActive)
                {
                    await refreshTokens.RevokeAllForUserAsync(id, exceptFamilyId: null, now, ct);
                }

                await unitOfWork.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<OneTimeTokenResponse> IssuePasswordResetTokenAsync(Guid id, CancellationToken cancellationToken)
    {
        _ = await users.GetResponseAsync(id, cancellationToken) ?? throw NotFound(id);
        var token = await oneTimeTokens.IssueAsync(id, OneTimeTokenPurpose.PasswordReset, currentUser.Id, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return token;
    }

    private static NotFoundException NotFound(Guid id) => new(ErrorCodes.UserNotFound, "User", id);

    private async Task EnsureEmailIsFreeAsync(string normalizedEmail, Guid? exceptUserId, CancellationToken cancellationToken)
    {
        if (await users.EmailExistsAsync(normalizedEmail, exceptUserId, cancellationToken))
        {
            throw new DuplicateResourceException("An account with this email already exists.");
        }
    }

    /// <summary>Nobody can hand out a permission they do not hold themselves; only a SuperAdmin is exempt.</summary>
    private async Task EnsureCanGrantAsync(IReadOnlyList<Guid> roleIds, CancellationToken cancellationToken)
    {
        var found = await roles.FindManyAsync(roleIds, cancellationToken);
        if (found.Count != roleIds.Distinct().Count())
        {
            throw new ValidationException([new ValidationFailure("RoleIds", "One or more roles do not exist.")]);
        }

        if (currentUser.Roles.Contains(SystemRoles.SuperAdmin, StringComparer.Ordinal))
        {
            return;
        }

        var missing = found.SelectMany(r => r.Permissions).Select(p => p.PermissionCode).FirstOrDefault(code => !currentUser.HasPermission(code));
        if (missing is not null)
        {
            throw new ForbiddenException(missing, "You cannot grant a role that holds permissions you do not have yourself.");
        }
    }

    private async Task EnsureNotLastSuperAdminAsync(Guid userId, CancellationToken cancellationToken)
    {
        var superAdmins = await users.LockActiveSuperAdminsAsync(cancellationToken);
        if (superAdmins.Contains(userId) && superAdmins.Count == 1)
        {
            throw new BusinessRuleException(ErrorCodes.LastSuperAdmin, "The last active SuperAdmin cannot be deactivated or lose the role.");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "UserRolesChanged {TargetUserId} {ByUserId}")]
    private partial void LogUserRolesChanged(Guid targetUserId, Guid byUserId);
}
