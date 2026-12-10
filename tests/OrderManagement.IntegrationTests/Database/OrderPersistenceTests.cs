using Microsoft.EntityFrameworkCore;
using OrderManagement.Orders.Domain;
using OrderManagement.Products.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.Testing.Fixtures;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Database;

[Collection(DatabaseTests.Name)]
public sealed class OrderPersistenceTests(PostgresContainerFixture db)
{
    private static readonly DateTimeOffset s_now = new(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Order_RoundTripsWithItemsHistoryAndDatabaseAssignedNumber()
    {
        var order = await SaveNewOrderAsync(quantity: 2, unitPrice: 2500m);

        await using var read = db.CreateDbContext();
        var loaded = await read.Orders.Include(o => o.Items).Include(o => o.StatusHistory).SingleAsync(o => o.Id == order.Id, Ct);

        loaded.OrderNumber.ShouldBeGreaterThan(0);
        loaded.Status.ShouldBe(OrderStatus.Pending);
        loaded.TotalAmount.ShouldBe(5000m);
        loaded.CreatedAt.ShouldBe(s_now);
        loaded.Items.ShouldHaveSingleItem().LineTotal.ShouldBe(5000m);
        loaded.StatusHistory.ShouldHaveSingleItem().ToStatus.ShouldBe(OrderStatus.Pending);
        (await db.ScalarAsync<string>($"SELECT status FROM oms.orders WHERE id = '{order.Id}'", Ct)).ShouldBe("Pending");
    }

    [Fact]
    public async Task Order_StaleVersion_IsRejectedAsConcurrencyConflict()
    {
        var order = await SaveNewOrderAsync(quantity: 1, unitPrice: 1000m);
        await using var first = db.CreateDbContext();
        await using var second = db.CreateDbContext();
        var a = await first.Orders.SingleAsync(o => o.Id == order.Id, Ct);
        var b = await second.Orders.SingleAsync(o => o.Id == order.Id, Ct);
        a.ChangeStatus(OrderStatus.Confirmed, ActorRef.System, null, s_now);
        b.ChangeStatus(OrderStatus.Cancelled, ActorRef.System, null, s_now);

        await first.SaveChangesAsync(Ct);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
        (await db.ScalarAsync<string>($"SELECT status FROM oms.orders WHERE id = '{order.Id}'", Ct)).ShouldBe("Confirmed");
    }

    private async Task<Order> SaveNewOrderAsync(int quantity, decimal unitPrice)
    {
        var product = Product.Create("Persisted " + Guid.NewGuid(), 10, unitPrice, s_now);
        var customerId = Guid.NewGuid();
        await db.InsertUserAsync(customerId, Ct);
        var order = Order.Create(customerId, "Jl. Contoh No. 1", [OrderItem.Create(product.Id, product.Name, product.Price, quantity)], ActorRef.System, s_now);
        await using var write = db.CreateDbContext();
        write.AddRange(product, order);
        await write.SaveChangesAsync(Ct);
        return order;
    }
}
