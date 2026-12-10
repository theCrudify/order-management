using Npgsql;
using OrderManagement.Testing.Fixtures;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Database;

[Collection(DatabaseTests.Name)]
public sealed class RelationshipTests(PostgresContainerFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OrderItem_WithUnknownOrder_IsRejected()
    {
        var productId = Guid.NewGuid();
        await db.InsertProductAsync(productId, stock: 10, Ct);

        var ex = await Should.ThrowAsync<PostgresException>(() => db.InsertItemAsync(Guid.NewGuid(), productId, 1, Ct));

        ex.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task OrderItem_WithUnknownProduct_IsRejected()
    {
        var orderId = Guid.NewGuid();
        await db.InsertOrderAsync(orderId, Ct);

        var ex = await Should.ThrowAsync<PostgresException>(() => db.InsertItemAsync(orderId, Guid.NewGuid(), 1, Ct));

        ex.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task Product_ReferencedByItem_CannotBeDeleted()
    {
        var (orderId, productId) = await InsertOrderWithItemAsync();

        var ex = await Should.ThrowAsync<PostgresException>(() => db.ExecuteAsync($"DELETE FROM oms.products WHERE id = '{productId}'", Ct));

        // ON DELETE RESTRICT reports 23503 up to PostgreSQL 17 and the more specific 23001 from 18 on.
        ex.SqlState.ShouldBeOneOf(PostgresErrorCodes.ForeignKeyViolation, PostgresErrorCodes.RestrictViolation);
        (await CountAsync("order_items", orderId)).ShouldBe(1);
    }

    [Fact]
    public async Task Order_Delete_CascadesToItemsAndHistory()
    {
        var (orderId, _) = await InsertOrderWithItemAsync();
        await db.InsertHistoryAsync(orderId, Ct);

        await db.ExecuteAsync($"DELETE FROM oms.orders WHERE id = '{orderId}'", Ct);

        (await CountAsync("order_items", orderId)).ShouldBe(0);
        (await CountAsync("order_status_history", orderId)).ShouldBe(0);
    }

    [Fact]
    public async Task OrderItem_DuplicateProductInSameOrder_IsRejected()
    {
        var (orderId, productId) = await InsertOrderWithItemAsync();

        var ex = await Should.ThrowAsync<PostgresException>(() => db.InsertItemAsync(orderId, productId, 1, Ct));

        ex.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task OrderItem_ZeroQuantity_IsRejected()
    {
        var orderId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        await db.InsertOrderAsync(orderId, Ct);
        await db.InsertProductAsync(productId, stock: 10, Ct);

        var ex = await Should.ThrowAsync<PostgresException>(() => db.InsertItemAsync(orderId, productId, 0, Ct));

        ex.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    private async Task<(Guid OrderId, Guid ProductId)> InsertOrderWithItemAsync()
    {
        var orderId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        await db.InsertOrderAsync(orderId, Ct);
        await db.InsertProductAsync(productId, stock: 10, Ct);
        await db.InsertItemAsync(orderId, productId, 1, Ct);
        return (orderId, productId);
    }

    private Task<long> CountAsync(string table, Guid orderId) =>
        db.ScalarAsync<long>($"SELECT count(*) FROM oms.{table} WHERE order_id = '{orderId}'", Ct);
}
