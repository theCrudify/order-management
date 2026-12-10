using System.Net;
using OrderManagement.Contracts.Orders;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.IntegrationTests.Database;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>Who may move an order where: the permission depends on the status being asked for.</summary>
[Collection(ApiTests.Name)]
public sealed class OrderStatusAccessTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    [Fact]
    public async Task Customer_CancelsOnlyTheirOwnOrder_AndCannotMoveItForward()
    {
        var product = await SeedProductAsync(stock: 10);
        using var owner = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var stranger = await Factory.CreateClientAsAsync(TestUsers.CustomerB);
        var order = await CreateOrderAsync(owner, TestUsers.CustomerA, (product, 4));

        foreach (var (target, permission) in new[]
                 {
                     (OrderStatuses.Confirmed, Permissions.OrdersStatusConfirm),
                     (OrderStatuses.Shipped, Permissions.OrdersStatusShip),
                     (OrderStatuses.Delivered, Permissions.OrdersStatusDeliver),
                 })
        {
            var problem = await owner.PatchApiAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest(target))
                .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            problem.GetProperty("meta").GetProperty("requiredPermission").GetString().ShouldBe(permission);
        }

        await stranger.PostApiAsync($"/orders/{order.Id}/cancel").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.OrderNotFound);
        await stranger.PatchApiAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatuses.Cancelled))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.OrderNotFound);
        (await StatusInDatabaseAsync(order.Id)).ShouldBe(OrderStatuses.Pending);
        (await StockAsync(product)).ShouldBe(6);

        await owner.PostApiAsync($"/orders/{order.Id}/cancel").ShouldBeAsync(HttpStatusCode.OK);
        (await StockAsync(product)).ShouldBe(10);
    }

    [Fact]
    public async Task Warehouse_ShipsAndDelivers_ButNeitherConfirmsNorCancels()
    {
        var id = Guid.NewGuid();
        await Factory.Database.InsertOrderAsync(id, Ct, OrderStatuses.Pending, TestUsers.CustomerA.Id);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        await warehouse.PatchApiAsync($"/orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Confirmed))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await warehouse.PatchApiAsync($"/orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Cancelled))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await warehouse.PostApiAsync($"/orders/{id}/cancel").ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        await ChangeStatusAsync(admin, id, OrderStatuses.Confirmed);
        await ChangeStatusAsync(warehouse, id, OrderStatuses.Shipped);
        (await ChangeStatusAsync(warehouse, id, OrderStatuses.Delivered)).Status.ShouldBe(OrderStatuses.Delivered);
    }

    [Fact]
    public async Task Admin_MayMakeEveryTransition()
    {
        var delivered = Guid.NewGuid();
        var cancelled = Guid.NewGuid();
        await Factory.Database.InsertOrderAsync(delivered, Ct, OrderStatuses.Pending, TestUsers.CustomerA.Id);
        await Factory.Database.InsertOrderAsync(cancelled, Ct, OrderStatuses.Pending, TestUsers.CustomerB.Id);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        await ChangeStatusAsync(admin, delivered, OrderStatuses.Confirmed);
        await ChangeStatusAsync(admin, delivered, OrderStatuses.Shipped);
        await ChangeStatusAsync(admin, delivered, OrderStatuses.Delivered);
        await admin.PostApiAsync($"/orders/{cancelled}/cancel").ShouldBeAsync(HttpStatusCode.OK);

        (await StatusInDatabaseAsync(delivered)).ShouldBe(OrderStatuses.Delivered);
        (await StatusInDatabaseAsync(cancelled)).ShouldBe(OrderStatuses.Cancelled);
    }

    [Fact]
    public async Task CustomRoleWithOnlyShip_CanOnlyShip()
    {
        var (roleId, userId, orderId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Factory.Database.ExecuteAsync($"INSERT INTO oms.roles (id, name, is_system, created_at) VALUES ('{roleId}', 'Courier', false, now())", Ct);
        await Factory.Database.ExecuteAsync($"INSERT INTO oms.role_permissions (role_id, permission_code) VALUES ('{roleId}', '{Permissions.OrdersStatusShip}')", Ct);
        await Factory.Database.InsertUserAsync(userId, Ct);
        await Factory.Database.ExecuteAsync($"INSERT INTO oms.user_roles (user_id, role_id, assigned_at) VALUES ('{userId}', '{roleId}', now())", Ct);
        await Factory.Database.InsertOrderAsync(orderId, Ct, OrderStatuses.Confirmed, TestUsers.CustomerA.Id);
        using var courier = Factory.CreateAnonymousClient();
        courier.DefaultRequestHeaders.Authorization = new("Bearer", await Factory.CreateAccessTokenAsync(userId));

        await courier.PostApiAsync($"/orders/{orderId}/cancel").ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await courier.PatchApiAsync($"/orders/{orderId}/status", new UpdateOrderStatusRequest(OrderStatuses.Delivered))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await courier.GetApiAsync($"/orders/{orderId}").ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        using var response = await courier.PatchApiAsync($"/orders/{orderId}/status", new UpdateOrderStatusRequest(OrderStatuses.Shipped));
        var shipped = await response.ReadAsync<OrderResponse>();
        shipped.Status.ShouldBe(OrderStatuses.Shipped);
        shipped.AllowedTransitions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Anonymous_Is401()
    {
        using var anonymous = Factory.CreateAnonymousClient();

        await anonymous.PatchApiAsync($"/orders/{Guid.NewGuid()}/status", new UpdateOrderStatusRequest(OrderStatuses.Confirmed))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await anonymous.PostApiAsync($"/orders/{Guid.NewGuid()}/cancel").ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
    }
}
