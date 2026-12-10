using OrderManagement.Contracts.Users;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Domain;
using OrderManagement.SharedKernel;

namespace OrderManagement.Identity.Application.Users;

public interface IUserRepository
{
    Task<User?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task<bool> EmailExistsAsync(string normalizedEmail, Guid? exceptUserId, CancellationToken cancellationToken);

    /// <summary>The user with the names of their roles and the union of those roles' permissions.</summary>
    Task<AccessProfile?> GetAccessProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserSecurityState?> GetSecurityStateAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Counts a failed sign-in in a single statement, so parallel attempts cannot overwrite each other.</summary>
    Task<FailedLoginState> RecordFailedLoginAsync(Guid userId, int maxAttempts, TimeSpan lockoutDuration, DateTimeOffset now, CancellationToken cancellationToken);

    Task<UserResponse?> GetResponseAsync(Guid userId, CancellationToken cancellationToken);

    Task<PagedResult<UserResponse>> SearchAsync(UserQueryParameters query, CancellationToken cancellationToken);

    /// <summary>Locks and returns the active SuperAdmins. Callers decide inside the same transaction.</summary>
    Task<IReadOnlyList<Guid>> LockActiveSuperAdminsAsync(CancellationToken cancellationToken);

    Task InvalidateTokensAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    Task InvalidateTokensForRoleAsync(Guid roleId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>True when the user exists, is active and holds the Customer role.</summary>
    Task<bool> IsActiveCustomerAsync(Guid userId, CancellationToken cancellationToken);

    void Add(User user);
}
