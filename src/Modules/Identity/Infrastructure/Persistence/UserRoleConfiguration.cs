using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Infrastructure.Persistence;

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(r => new { r.UserId, r.RoleId });

        // Restrict: a role that is still assigned to someone cannot be deleted.
        builder.HasOne(r => r.Role).WithMany().HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.AssignedByUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(r => r.RoleId);
    }
}
