using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Products.Domain;

namespace OrderManagement.Products.Infrastructure;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", t =>
        {
            // Last line of defence: stock can never go negative, whatever the application does.
            t.HasCheckConstraint("ck_products_stock_quantity_non_negative", "stock_quantity >= 0");
            t.HasCheckConstraint("ck_products_price_non_negative", "price >= 0");
        });
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(Product.NameMaxLength);
        builder.HasIndex(p => p.Name).IsUnique();
        builder.Property(p => p.Price).HasPrecision(18, 2);
        builder.Property(p => p.Version).HasDefaultValue(1);
    }
}
