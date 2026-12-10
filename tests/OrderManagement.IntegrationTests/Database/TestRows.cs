using OrderManagement.Testing.Fixtures;

namespace OrderManagement.IntegrationTests.Database;

/// <summary>Raw inserts that bypass the application, so tests prove what the database itself enforces.</summary>
internal static class TestRows
{
    public static Task<int> InsertProductAsync(this PostgresContainerFixture db, Guid id, int stock, CancellationToken ct, string? name = null) =>
        db.ExecuteAsync(
            $"""
            INSERT INTO oms.products (id, name, stock_quantity, price, version, created_at, updated_at)
            VALUES ('{id}', '{name ?? "Product " + id}', {stock}, 1000, 1, now(), now())
            """,
            ct);

    public static Task<int> InsertOrderAsync(this PostgresContainerFixture db, Guid id, CancellationToken ct, string status = "Pending") =>
        db.ExecuteAsync(
            $"""
            INSERT INTO oms.orders (id, customer_id, status, shipping_address, total_amount, version, created_at, updated_at)
            VALUES ('{id}', '{Guid.NewGuid()}', '{status}', 'Jl. Contoh No. 1', 0, 1, now(), now())
            """,
            ct);

    public static Task<int> InsertItemAsync(this PostgresContainerFixture db, Guid orderId, Guid productId, int quantity, CancellationToken ct) =>
        db.ExecuteAsync(
            $"""
            INSERT INTO oms.order_items (id, order_id, product_id, product_name, unit_price, quantity, line_total)
            VALUES ('{Guid.NewGuid()}', '{orderId}', '{productId}', 'Snapshot', 1000, {quantity}, 1000)
            """,
            ct);

    public static Task<int> InsertHistoryAsync(this PostgresContainerFixture db, Guid orderId, CancellationToken ct) =>
        db.ExecuteAsync(
            $"""
            INSERT INTO oms.order_status_history (order_id, to_status, changed_by, changed_at)
            VALUES ('{orderId}', 'Pending', 'system', now())
            """,
            ct);
}
