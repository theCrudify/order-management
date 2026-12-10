using System.Net;
using OrderManagement.Contracts.Orders;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.IntegrationTests.Database;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

[Collection(ApiTests.Name)]
public sealed class OrderStatusEndpointsTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    [Fact]
    public async Task FullLifecycle_RaisesTheVersionEachStep_AndRecordsWhoDidWhat()
    {
        var product = await SeedProductAsync(stock: 10);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        var order = await CreateOrderAsync(customer, TestUsers.CustomerA, (product, 4));

        using var confirmedResponse = await admin.PatchApiAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest("confirmed", "  Payment received  "));
        var confirmed = await confirmedResponse.ReadAsync<OrderResponse>();
        var shipped = await ChangeStatusAsync(warehouse, order.Id, OrderStatuses.Shipped);
        var delivered = await ChangeStatusAsync(warehouse, order.Id, OrderStatuses.Delivered);

        confirmedResponse.Headers.ETag!.Tag.ShouldBe("\"2\"");
        new[] { confirmed, shipped, delivered }.Select(o => (o.Status, o.Version))
            .ShouldBe([(OrderStatuses.Confirmed, 2), (OrderStatuses.Shipped, 3), (OrderStatuses.Delivered, 4)]);
        delivered.UpdatedAt.ShouldBeGreaterThanOrEqualTo(order.UpdatedAt);
        delivered.CancelledAt.ShouldBeNull();
        (await StockAsync(product)).ShouldBe(6);

        var history = await HistoryAsync(admin, order.Id);
        history.Select(h => (h.FromStatus, h.ToStatus, h.ChangedByUserId, h.ChangedBy, h.Reason)).ShouldBe(
        [
            (null, OrderStatuses.Pending, TestUsers.CustomerA.Id, TestUsers.CustomerA.FullName, null),
            (OrderStatuses.Pending, OrderStatuses.Confirmed, TestUsers.Admin1.Id, TestUsers.Admin1.FullName, "Payment received"),
            (OrderStatuses.Confirmed, OrderStatuses.Shipped, TestUsers.Warehouse1.Id, TestUsers.Warehouse1.FullName, null),
            (OrderStatuses.Shipped, OrderStatuses.Delivered, TestUsers.Warehouse1.Id, TestUsers.Warehouse1.FullName, null),
        ]);
        AllLoggedText().ShouldContain("OrderStatusChanged");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_FromPendingOrConfirmed_ReturnsEveryItemToStock(bool confirmFirst)
    {
        var rice = await SeedProductAsync(stock: 10);
        var sugar = await SeedProductAsync(stock: 7);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        var order = await CreateOrderAsync(customer, TestUsers.CustomerA, (rice, 4), (sugar, 7));
        if (confirmFirst)
        {
            await ChangeStatusAsync(admin, order.Id, OrderStatuses.Confirmed);
        }

        using var response = await admin.PostApiAsync($"/orders/{order.Id}/cancel", new CancelOrderRequest("Customer changed their mind"));
        var cancelled = await response.ReadAsync<OrderResponse>();

        cancelled.Status.ShouldBe(OrderStatuses.Cancelled);
        cancelled.CancelReason.ShouldBe("Customer changed their mind");
        cancelled.CancelledAt.ShouldNotBeNull();
        cancelled.AllowedTransitions.ShouldBeEmpty();
        response.Headers.ETag!.Tag.ShouldBe($"\"{cancelled.Version}\"");
        (await StockAsync(rice)).ShouldBe(10);
        (await StockAsync(sugar)).ShouldBe(7);

        // A second cancel must not hand the stock back again.
        await admin.PostApiAsync($"/orders/{order.Id}/cancel").ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.OrderNotCancellable);
        (await StockAsync(rice)).ShouldBe(10);
    }

    [Fact]
    public async Task PatchToCancelled_DoesExactlyWhatTheCancelEndpointDoes()
    {
        var product = await SeedProductAsync(stock: 10);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var viaPatch = await CreateOrderAsync(customer, TestUsers.CustomerA, (product, 2));
        var viaCancel = await CreateOrderAsync(customer, TestUsers.CustomerA, (product, 3));

        var patched = await ChangeStatusAsync(customer, viaPatch.Id, OrderStatuses.Cancelled, "No longer needed");
        using var response = await customer.PostApiAsync($"/orders/{viaCancel.Id}/cancel", new CancelOrderRequest("No longer needed"));
        var cancelled = await response.ReadAsync<OrderResponse>();

        (patched.Status, patched.Version, patched.CancelReason, patched.CancelledAt is not null)
            .ShouldBe((cancelled.Status, cancelled.Version, cancelled.CancelReason, cancelled.CancelledAt is not null));
        (await StockAsync(product)).ShouldBe(10);
        (await HistoryAsync(customer, viaPatch.Id)).Select(h => (h.FromStatus, h.ToStatus, h.Reason))
            .ShouldBe((await HistoryAsync(customer, viaCancel.Id)).Select(h => (h.FromStatus, h.ToStatus, h.Reason)));
    }

    [Fact]
    public async Task ShippedDeliveredAndCancelledOrders_CannotBeCancelled_AndStockStaysPut()
    {
        var product = await SeedProductAsync(stock: 10);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        var order = await CreateOrderAsync(admin, TestUsers.CustomerA, (product, 4));
        await ChangeStatusAsync(admin, order.Id, OrderStatuses.Confirmed);
        await ChangeStatusAsync(admin, order.Id, OrderStatuses.Shipped);

        await admin.PostApiAsync($"/orders/{order.Id}/cancel").ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.OrderNotCancellable);
        var invalid = await admin.PatchApiAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatuses.Confirmed))
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidStatusTransition);
        invalid.GetProperty("meta").GetProperty("allowedTransitions").EnumerateArray().Select(e => e.GetString()).ShouldBe([OrderStatuses.Delivered]);

        await ChangeStatusAsync(admin, order.Id, OrderStatuses.Delivered);
        await admin.PostApiAsync($"/orders/{order.Id}/cancel").ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.OrderNotCancellable);
        (await StockAsync(product)).ShouldBe(6);
        (await HistoryAsync(admin, order.Id)).Count.ShouldBe(4);
    }

    [Fact]
    public async Task IfMatch_GuardsTheUpdate_AndAStaleVersionSaysWhatChanged()
    {
        var product = await SeedProductAsync(stock: 10);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        using var other = await Factory.CreateClientAsAsync(TestUsers.Admin2);
        var order = await CreateOrderAsync(admin, TestUsers.CustomerA, (product, 4));

        await ChangeStatusAsync(other, order.Id, OrderStatuses.Confirmed, ifMatch: "\"1\"");
        var conflict = await admin.SendAsync(HttpMethod.Post, $"/orders/{order.Id}/cancel", ifMatch: "\"1\"")
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);

        var meta = conflict.GetProperty("meta");
        meta.GetProperty("currentStatus").GetString().ShouldBe(OrderStatuses.Confirmed);
        meta.GetProperty("currentVersion").GetInt32().ShouldBe(2);
        meta.GetProperty("lastChangedBy").GetString().ShouldBe(TestUsers.Admin2.FullName);
        conflict.GetProperty("detail").GetString()!.ShouldContain(order.OrderNumber);
        (await StockAsync(product)).ShouldBe(6);
        AllLoggedText().ShouldContain("ConcurrencyConflict");

        // The weak form and the current version are accepted.
        (await ChangeStatusAsync(admin, order.Id, OrderStatuses.Shipped, ifMatch: "W/\"2\"")).Version.ShouldBe(3);
    }

    [Fact]
    public async Task BadInput_Is400_UnknownOrderIs404()
    {
        var id = Guid.NewGuid();
        await Factory.Database.InsertOrderAsync(id, Ct, customerId: TestUsers.CustomerA.Id);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        await admin.PatchApiAsync($"/orders/{id}/status", new { status = "Lost" }).ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await admin.PatchApiAsync($"/orders/{id}/status", new { }).ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await admin.PatchApiAsync($"/orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Confirmed, new string('x', 501)))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await admin.PostApiAsync($"/orders/{id}/cancel", new CancelOrderRequest(new string('x', 501)))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        using var noBody = await admin.SendAsync(HttpMethod.Patch, $"/orders/{id}/status");
        noBody.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var badETag = await admin.PatchApiAsync($"/orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Confirmed), ifMatch: "three")
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        badETag.GetProperty("errors").GetProperty("If-Match").GetArrayLength().ShouldBe(1);
        (await StatusInDatabaseAsync(id)).ShouldBe(OrderStatuses.Pending);

        await admin.PatchApiAsync($"/orders/{Guid.NewGuid()}/status", new UpdateOrderStatusRequest(OrderStatuses.Confirmed))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.OrderNotFound);
        await admin.PostApiAsync($"/orders/{Guid.NewGuid()}/cancel").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.OrderNotFound);
    }

    [Theory]
    [InlineData("Pending", "Confirmed,Cancelled")]
    [InlineData("Confirmed", "Shipped,Cancelled")]
    [InlineData("Shipped", "Delivered")]
    [InlineData("Delivered", "")]
    [InlineData("Cancelled", "")]
    public async Task AllowedTransitions_ForAnAdmin_AreExactlyThoseOfTheBrief(string status, string expected)
    {
        var id = Guid.NewGuid();
        await Factory.Database.InsertOrderAsync(id, Ct, status, TestUsers.CustomerA.Id);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await admin.GetApiAsync($"/orders/{id}");

        (await response.ReadAsync<OrderResponse>()).AllowedTransitions.ShouldBe(expected.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task AllowedTransitions_ShowOnlyWhatTheCallerMayDo()
    {
        var pending = Guid.NewGuid();
        var confirmed = Guid.NewGuid();
        await Factory.Database.InsertOrderAsync(pending, Ct, OrderStatuses.Pending, TestUsers.CustomerA.Id);
        await Factory.Database.InsertOrderAsync(confirmed, Ct, OrderStatuses.Confirmed, TestUsers.CustomerA.Id);
        using var owner = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);

        (await AllowedAsync(owner, pending)).ShouldBe([OrderStatuses.Cancelled]);
        (await AllowedAsync(owner, confirmed)).ShouldBe([OrderStatuses.Cancelled]);
        (await AllowedAsync(warehouse, pending)).ShouldBeEmpty();
        (await AllowedAsync(warehouse, confirmed)).ShouldBe([OrderStatuses.Shipped]);
    }

    private static async Task<IReadOnlyList<string>> AllowedAsync(HttpClient client, Guid orderId)
    {
        using var response = await client.GetApiAsync($"/orders/{orderId}");
        return (await response.ReadAsync<OrderResponse>()).AllowedTransitions;
    }
}
