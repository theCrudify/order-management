using Microsoft.EntityFrameworkCore;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Infrastructure.Seeding;

/// <summary>Creates accounts from the command line. Passwords come from the caller, never from a file.</summary>
public sealed class AccountSeeder(DbContext db, IPasswordHasher passwordHasher, TimeProvider clock)
{
    /// <summary>Creates the user if the email is new; otherwise leaves it alone unless <paramref name="resetPassword"/> is set.</summary>
    /// <returns>True when a user was created.</returns>
    public async Task<bool> EnsureUserAsync(Guid? id, string email, string fullName, string password, Guid roleId, bool resetPassword, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var normalized = User.NormalizeEmail(email);
        var user = await db.Set<User>().Include(u => u.Roles).FirstOrDefaultAsync(u => u.Email == normalized, cancellationToken);
        var created = user is null;
        if (user is null)
        {
            user = User.Create(email, fullName, now, id);
            user.SetPassword(passwordHasher.Hash(password), now);
            db.Set<User>().Add(user);
        }
        else if (resetPassword)
        {
            user.SetPassword(passwordHasher.Hash(password), now);
        }

        if (user.Roles.All(r => r.RoleId != roleId))
        {
            user.ReplaceRoles([.. user.Roles.Select(r => r.RoleId), roleId], assignedBy: null, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return created;
    }
}
