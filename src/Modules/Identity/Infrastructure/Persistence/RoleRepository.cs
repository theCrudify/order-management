using Microsoft.EntityFrameworkCore;
using OrderManagement.Contracts.Roles;
using OrderManagement.Identity.Application.Roles;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Infrastructure.Persistence;

internal sealed class RoleRepository(DbContext db) : IRoleRepository
{
    public Task<Role?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Role>().Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Role>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Set<Role>().AsNoTracking().Include(r => r.Permissions).Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RoleResponse>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<Role>().AsNoTracking()
            .OrderByDescending(r => r.IsSystem).ThenBy(r => r.Name)
            .Select(r => new RoleResponse(r.Id, r.Name, r.Description, r.IsSystem, r.Permissions.Select(p => p.PermissionCode).OrderBy(c => c).ToList()))
            .ToListAsync(cancellationToken);

    public Task<bool> NameExistsAsync(string name, Guid? exceptRoleId, CancellationToken cancellationToken) =>
        db.Set<Role>().AnyAsync(r => r.Name == name && r.Id != exceptRoleId, cancellationToken);

    public Task<bool> IsInUseAsync(Guid roleId, CancellationToken cancellationToken) =>
        db.Set<UserRole>().AnyAsync(ur => ur.RoleId == roleId, cancellationToken);

    public void Add(Role role) => db.Set<Role>().Add(role);

    public void Remove(Role role) => db.Set<Role>().Remove(role);
}
