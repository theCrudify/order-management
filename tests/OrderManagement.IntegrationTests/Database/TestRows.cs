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

    public static Task<int> InsertUserAsync(this PostgresContainerFixture db, Guid id, CancellationToken ct) =>
        db.ExecuteAsync(
            $"""
            INSERT INTO oms.users (id, email, full_name, is_active, token_version, failed_login_count, created_at, updated_at)
            VALUES ('{id}', '{id}@test.local', 'Test User', true, 1, 0, now(), now())
            """,
            ct);

    /// <summary>Inserts an order and, unless <paramref name="customerId"/> is given, the customer it belongs to.</summary>
    public static async Task<int> InsertOrderAsync(
        this PostgresContainerFixture db, Guid id, CancellationToken ct, string status = "Pending", Guid? customerId = null, DateTimeOffset? createdAt = null, decimal total = 0)
    {
        if (customerId is null)
        {
            customerId = Guid.NewGuid();
            await db.InsertUserAsync(customerId.Value, ct);
        }

        var created = createdAt is null ? "now()" : $"'{createdAt.Value.UtcDateTime:yyyy-MM-dd HH:mm:ss.ffffff}+00'";
        return await db.ExecuteAsync(
            string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"""
                INSERT INTO oms.orders (id, customer_id, status, shipping_address, total_amount, version, created_at, updated_at)
                VALUES ('{id}', '{customerId}', '{status}', 'Jl. Contoh No. 1', {total}, 1, {created}, {created})
                """),
            ct);
    }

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
