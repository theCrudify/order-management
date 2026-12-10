using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Application.Idempotency;
using OrderManagement.Common.Infrastructure;
using OrderManagement.Common.Infrastructure.Persistence;
using OrderManagement.Identity.Domain;
using OrderManagement.Identity.Infrastructure;
using OrderManagement.Orders.Domain;
using OrderManagement.Orders.Infrastructure;
using OrderManagement.Products.Domain;
using OrderManagement.Products.Infrastructure;

namespace OrderManagement.Database;

/// <summary>
/// The one context that knows every table, so an order, its stock deduction and its idempotency record commit in
/// one transaction. Each module keeps its own table mappings; repositories only see <see cref="DbContext"/>.
/// </summary>
public sealed class OmsDbContext(DbContextOptions<OmsDbContext> options) : DbContext(options)
{
    public const string Schema = NpgsqlOptions.Schema;

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<OneTimeToken> OneTimeTokens => Set<OneTimeToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CommonModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProductsModule).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrdersModule).Assembly);
    }
}
