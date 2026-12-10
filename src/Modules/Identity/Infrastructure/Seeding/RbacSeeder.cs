using Microsoft.EntityFrameworkCore;
using OrderManagement.Identity.Domain;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Identity.Infrastructure.Seeding;

/// <summary>
/// Brings the permission and built-in role tables in line with the lists in code. Safe to run repeatedly
/// and from several instances at once: every statement is an upsert.
/// </summary>
public sealed class RbacSeeder(DbContext db, TimeProvider clock)
{
    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var permission in Permissions.All)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO oms.permissions (code, description, group_name) VALUES ({permission.Code}, {permission.Description}, {permission.Group})
                ON CONFLICT (code) DO UPDATE SET description = EXCLUDED.description, group_name = EXCLUDED.group_name
                """,
                cancellationToken);
        }

        var known = Permissions.All.Select(p => p.Code).ToArray();
        await db.Set<Permission>().Where(p => !known.Contains(p.Code)).ExecuteDeleteAsync(cancellationToken);

        foreach (var role in SystemRoles.All)
        {
            var created = await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO oms.roles (id, name, description, is_system, created_at) VALUES ({role.Id}, {role.Name}, {role.Description}, true, {now})
                ON CONFLICT DO NOTHING
                """,
                cancellationToken);

            // Defaults apply to a new role only; later edits made through the API are kept. SuperAdmin is the
            // exception: it always receives every permission, including ones added by a newer release.
            if (created == 1 || role.Id == SystemRoles.SuperAdminId)
            {
                foreach (var code in role.Permissions)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"INSERT INTO oms.role_permissions (role_id, permission_code) VALUES ({role.Id}, {code}) ON CONFLICT DO NOTHING",
                        cancellationToken);
                }
            }
        }
    }
}
