using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Identity.Domain;
using OrderManagement.Orders.Domain;

namespace OrderManagement.Orders.Infrastructure;

internal sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<OrderStatusHistory> builder)
    {
        builder.ToTable("order_status_history");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.FromStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.ToStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.ChangedBy).HasMaxLength(100);
        builder.Property(h => h.Reason).HasMaxLength(500);
        // Null only for system actions; the name in changed_by is a snapshot that survives renames.
        builder.HasOne<User>().WithMany().HasForeignKey(h => h.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(h => new { h.OrderId, h.ChangedAt });
    }
}
