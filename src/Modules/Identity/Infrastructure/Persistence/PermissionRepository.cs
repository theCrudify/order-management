using Microsoft.EntityFrameworkCore;
using OrderManagement.Contracts.Roles;
using OrderManagement.Identity.Application.Roles;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Infrastructure.Persistence;

internal sealed class PermissionRepository(DbContext db) : IPermissionRepository
{
    public async Task<IReadOnlyList<PermissionResponse>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<Permission>().AsNoTracking()
            .OrderBy(p => p.GroupName).ThenBy(p => p.Code)
            .Select(p => new PermissionResponse(p.Code, p.Description, p.GroupName))
            .ToListAsync(cancellationToken);
}
