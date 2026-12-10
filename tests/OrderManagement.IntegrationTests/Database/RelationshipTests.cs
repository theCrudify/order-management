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

    [Fact]
    public async Task Order_WithUnknownCustomer_IsRejected()
    {
        var ex = await Should.ThrowAsync<PostgresException>(() => db.InsertOrderAsync(Guid.NewGuid(), Ct, customerId: Guid.NewGuid()));

        ex.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        ex.ConstraintName.ShouldBe("fk_orders_users_customer_id");
    }

    [Fact]
    public async Task User_WithOrders_CannotBeDeleted()
    {
        var customerId = Guid.NewGuid();
        await db.InsertUserAsync(customerId, Ct);
        await db.InsertOrderAsync(Guid.NewGuid(), Ct, customerId: customerId);

        var ex = await Should.ThrowAsync<PostgresException>(() => db.ExecuteAsync($"DELETE FROM oms.users WHERE id = '{customerId}'", Ct));

        // RESTRICT is reported as 23001 from PostgreSQL 18 and as 23503 before that.
        ex.SqlState.ShouldBeOneOf(PostgresErrorCodes.RestrictViolation, PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task StatusHistory_ChangedByUnknownUser_IsRejected()
    {
        var orderId = Guid.NewGuid();
        await db.InsertOrderAsync(orderId, Ct);

        var ex = await Should.ThrowAsync<PostgresException>(() => db.ExecuteAsync(
            $"""
            INSERT INTO oms.order_status_history (order_id, to_status, changed_by_user_id, changed_by, changed_at)
            VALUES ('{orderId}', 'Confirmed', '{Guid.NewGuid()}', 'Ghost', now())
            """,
            Ct));

        ex.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task UserRole_NeedsAnExistingUserAndRole()
    {
        var userId = Guid.NewGuid();
        await db.InsertUserAsync(userId, Ct);

        var ex = await Should.ThrowAsync<PostgresException>(() => db.ExecuteAsync(
            $"INSERT INTO oms.user_roles (user_id, role_id, assigned_at) VALUES ('{userId}', '{Guid.NewGuid()}', now())", Ct));

        ex.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task RolePermission_NeedsAnExistingPermission_AndGoesAwayWithItsRole()
    {
        var roleId = Guid.NewGuid();
        var code = "test." + roleId.ToString("N");
        await db.ExecuteAsync($"INSERT INTO oms.roles (id, name, is_system, created_at) VALUES ('{roleId}', 'Role {roleId}', false, now())", Ct);

        var ex = await Should.ThrowAsync<PostgresException>(() => db.ExecuteAsync(
            $"INSERT INTO oms.role_permissions (role_id, permission_code) VALUES ('{roleId}', '{code}')", Ct));
        ex.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);

        await db.ExecuteAsync($"INSERT INTO oms.permissions (code, description, group_name) VALUES ('{code}', 'Test', 'Test')", Ct);
        await db.ExecuteAsync($"INSERT INTO oms.role_permissions (role_id, permission_code) VALUES ('{roleId}', '{code}')", Ct);
        await db.ExecuteAsync($"DELETE FROM oms.roles WHERE id = '{roleId}'", Ct);

        (await db.ScalarAsync<long>($"SELECT count(*) FROM oms.role_permissions WHERE role_id = '{roleId}'", Ct)).ShouldBe(0);
    }
}
