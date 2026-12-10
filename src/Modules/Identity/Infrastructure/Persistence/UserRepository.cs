using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Infrastructure.Persistence;
using OrderManagement.Contracts.Users;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Application.Users;
using OrderManagement.Identity.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Identity.Infrastructure.Persistence;

internal sealed class UserRepository(DbContext db) : IUserRepository
{
    public Task<User?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<User>().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Set<User>().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

    public Task<bool> EmailExistsAsync(string normalizedEmail, Guid? exceptUserId, CancellationToken cancellationToken) =>
        db.Set<User>().AnyAsync(u => u.Email == normalizedEmail && u.Id != exceptUserId, cancellationToken);

    public async Task<AccessProfile?> GetAccessProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await FindAsync(userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var roles = await db.Set<UserRole>().Where(ur => ur.UserId == userId).Select(ur => ur.Role!.Name).OrderBy(n => n).ToListAsync(cancellationToken);
        var permissions = await db.Set<UserRole>()
            .Where(ur => ur.UserId == userId)
            .Join(db.Set<RolePermission>(), ur => ur.RoleId, rp => rp.RoleId, (_, rp) => rp.PermissionCode)
            .Distinct()
            .OrderBy(code => code)
            .ToListAsync(cancellationToken);
        return new AccessProfile(user, roles, permissions);
    }

    public Task<UserSecurityState?> GetSecurityStateAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Set<User>().AsNoTracking().Where(u => u.Id == userId).Select(u => new UserSecurityState(u.TokenVersion, u.IsActive)).FirstOrDefaultAsync(cancellationToken);

    public async Task<FailedLoginState> RecordFailedLoginAsync(Guid userId, int maxAttempts, TimeSpan lockoutDuration, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // One statement: the counter can never lose an increment, however many attempts arrive at once.
        // A lockout that has run out starts the count again from one.
        var lockUntil = now + lockoutDuration;
        var rows = await db.QueryRawAsync(
            $"""
            UPDATE oms.users SET
                failed_login_count = CASE WHEN lockout_until IS NOT NULL AND lockout_until <= {now} THEN 1 ELSE failed_login_count + 1 END,
                lockout_until = CASE
                    WHEN lockout_until > {now} THEN lockout_until
                    WHEN lockout_until IS NULL AND failed_login_count + 1 >= {maxAttempts} THEN {lockUntil}
                    ELSE NULL END
            WHERE id = {userId}
            RETURNING failed_login_count, lockout_until
            """,
            r => new FailedLoginState(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetFieldValue<DateTimeOffset>(1)),
            cancellationToken);
        return rows.Count == 1 ? rows[0] : new FailedLoginState(0, null);
    }

    public Task<UserResponse?> GetResponseAsync(Guid userId, CancellationToken cancellationToken) =>
        Project(db.Set<User>().AsNoTracking().Where(u => u.Id == userId)).FirstOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<UserResponse>> SearchAsync(UserQueryParameters query, CancellationToken cancellationToken)
    {
        var page = new PageRequest(query.Page, query.PageSize);
        var users = db.Set<User>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            users = users.Where(u => u.Roles.Any(r => r.Role!.Name == query.Role));
        }

        if (query.IsActive is { } isActive)
        {
            users = users.Where(u => u.IsActive == isActive);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = "%" + LikePattern.Escape(query.Search.Trim()) + "%";
            users = users.Where(u => EF.Functions.ILike(u.Email, pattern, LikePattern.EscapeCharacter) || EF.Functions.ILike(u.FullName, pattern, LikePattern.EscapeCharacter));
        }

        var total = await users.LongCountAsync(cancellationToken);
        var items = await Project(users.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id).Skip(page.Skip).Take(page.PageSize)).ToListAsync(cancellationToken);
        return new PagedResult<UserResponse>(items, page.Page, page.PageSize, total);
    }

    public Task<IReadOnlyList<Guid>> LockActiveSuperAdminsAsync(CancellationToken cancellationToken)
    {
        // Rows are locked in id order so two transactions asking at once queue up instead of deadlocking.
        var superAdminRole = SystemRoles.SuperAdminId;
        return LockAsync();

        async Task<IReadOnlyList<Guid>> LockAsync() => await db.QueryRawAsync(
            $"""
            SELECT u.id FROM oms.users u
            WHERE u.is_active AND EXISTS (SELECT 1 FROM oms.user_roles ur WHERE ur.user_id = u.id AND ur.role_id = {superAdminRole})
            ORDER BY u.id
            FOR UPDATE OF u
            """,
            r => r.GetGuid(0),
            cancellationToken);
    }

    public Task InvalidateTokensAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Set<User>().Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1).SetProperty(u => u.UpdatedAt, now), cancellationToken);

    public Task InvalidateTokensForRoleAsync(Guid roleId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Set<User>().Where(u => u.Roles.Any(r => r.RoleId == roleId))
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1).SetProperty(u => u.UpdatedAt, now), cancellationToken);

    public Task<bool> IsActiveCustomerAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Set<User>().AnyAsync(u => u.Id == userId && u.IsActive && u.Roles.Any(r => r.RoleId == SystemRoles.CustomerId), cancellationToken);

    public void Add(User user) => db.Set<User>().Add(user);

    private static IQueryable<UserResponse> Project(IQueryable<User> users) => users.Select(u => new UserResponse(
        u.Id,
        u.Email,
        u.FullName,
        u.IsActive,
        u.PasswordHash != null,
        u.Roles.Select(r => r.Role!.Name).OrderBy(n => n).ToList(),
        u.CreatedAt,
        u.LastLoginAt));
}
