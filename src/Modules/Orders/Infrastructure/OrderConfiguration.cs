using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Identity.Domain;
using OrderManagement.Orders.Domain;

namespace OrderManagement.Orders.Infrastructure;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    internal const string StatusCheckSql = "('Pending','Confirmed','Shipped','Delivered','Cancelled')";

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", t => t.HasCheckConstraint("ck_orders_status", $"status in {StatusCheckSql}"));
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.OrderNumber).UseIdentityAlwaysColumn();
        builder.HasIndex(o => o.OrderNumber).IsUnique();
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.ShippingAddress).HasMaxLength(Order.ShippingAddressMaxLength);
        builder.Property(o => o.TotalAmount).HasPrecision(18, 2);
        builder.Property(o => o.Version).HasDefaultValue(1).IsConcurrencyToken();
        builder.Property(o => o.CancelReason).HasMaxLength(500);
        builder.Ignore(o => o.DisplayNumber);

        // The customer is a real user ("User membuat order"); a user with orders cannot be deleted.
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.StatusHistory).WithOne().HasForeignKey(h => h.OrderId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.CustomerId, o.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(o => new { o.Status, o.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(o => new { o.CreatedAt, o.Id }).IsDescending(true, true);
    }
}
