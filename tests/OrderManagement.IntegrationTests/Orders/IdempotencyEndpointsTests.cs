using System.Net;
using OrderManagement.Contracts.Orders;
using OrderManagement.Contracts.Products;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>A retry with the same Idempotency-Key gets the first answer again and changes nothing.</summary>
[Collection(ApiTests.Name)]
public sealed class IdempotencyEndpointsTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    private static string NewKey() => Guid.NewGuid().ToString();

    [Fact]
    public async Task CreateOrder_Retried_ReturnsTheSameResponse_AndCreatesOneOrder()
    {
        var product = await SeedProductAsync(stock: 15);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var key = NewKey();
        var request = OrderFor(TestUsers.CustomerA, (product, 10));

        using var first = await client.PostApiAsync("/orders", request, idempotencyKey: key);
        using var retry = await client.PostApiAsync("/orders", request, idempotencyKey: key);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        first.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        retry.StatusCode.ShouldBe(HttpStatusCode.Created);
        retry.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await retry.Content.ReadAsStringAsync(Ct)).ShouldBe(await first.Content.ReadAsStringAsync(Ct));
        retry.Headers.Location.ShouldBe(first.Headers.Location);
        retry.Headers.ETag.ShouldBe(first.Headers.ETag);
        (await CountAsync("oms.orders")).ShouldBe(1);
        (await StockAsync(product)).ShouldBe(5);
        AllLoggedText().ShouldContain("IdempotentReplay");
    }

    [Fact]
    public async Task CreateOrder_SameRequestWrittenDifferently_IsStillARetry()
    {
        var first = await SeedProductAsync(stock: 10);
        var second = await SeedProductAsync(stock: 10);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var key = NewKey();

        var created = await CreateWithKeyAsync(client, key, new CreateOrderRequest(TestUsers.CustomerA.Id, [new(first, 1), new(second, 2)], Address));
        using var retry = await client.PostApiAsync(
            "/orders", new CreateOrderRequest(TestUsers.CustomerA.Id, [new(second, 2), new(first, 1)], $"  {Address} "), idempotencyKey: key);

        (await retry.ReadAsync<OrderResponse>(HttpStatusCode.Created)).Id.ShouldBe(created.Id);
        (await CountAsync("oms.orders")).ShouldBe(1);
    }

    [Fact]
    public async Task SameKeyWithADifferentRequest_Is422()
    {
        var product = await SeedProductAsync(stock: 15);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var key = NewKey();
        await CreateWithKeyAsync(client, key, OrderFor(TestUsers.CustomerA, (product, 2)));

        await client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 3)), idempotencyKey: key)
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);

        (await CountAsync("oms.orders")).ShouldBe(1);
        (await StockAsync(product)).ShouldBe(13);
        AllLoggedText().ShouldContain("IdempotencyKeyReused");
    }

    [Fact]
    public async Task KeyIsRequiredOnCreateAndRestock_AndMustBeWellFormed()
    {
        var product = await SeedProductAsync(stock: 15);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        var order = OrderFor(TestUsers.CustomerA, (product, 1));

        await customer.PostApiAsync("/orders", order, idempotencyKey: HttpTestExtensions.NoIdempotencyKey)
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.IdempotencyKeyRequired);
        await warehouse.PostApiAsync($"/products/{product}/restock", new RestockProductRequest(5), idempotencyKey: HttpTestExtensions.NoIdempotencyKey)
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.IdempotencyKeyRequired);
        foreach (var bad in new[] { "has space", "semi;colon", new string('k', 101) })
        {
            await customer.PostApiAsync("/orders", order, idempotencyKey: bad).ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.IdempotencyKeyInvalid);
        }

        // Where the key is optional a malformed one is still refused rather than silently ignored.
        await customer.PatchApiAsync($"/orders/{Guid.NewGuid()}/status", new UpdateOrderStatusRequest(OrderStatuses.Cancelled), idempotencyKey: "has space")
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.IdempotencyKeyInvalid);

        (await StockAsync(product)).ShouldBe(15);
        (await CountAsync("oms.idempotency_records")).ShouldBe(0);
        await customer.PostApiAsync("/orders", order, idempotencyKey: new string('k', 100)).ShouldBeAsync(HttpStatusCode.Created);
    }

    [Fact]
    public async Task FailedRequest_DoesNotKeepTheKey_SoTheRetryCanSucceed()
    {
        var product = await SeedProductAsync(stock: 3);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        var key = NewKey();
        var request = OrderFor(TestUsers.CustomerA, (product, 5));

        await customer.PostApiAsync("/orders", request, idempotencyKey: key).ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.InsufficientStock);
        (await CountAsync("oms.idempotency_records")).ShouldBe(0);
        await warehouse.PostApiAsync($"/products/{product}/restock", new RestockProductRequest(10)).ShouldBeAsync(HttpStatusCode.OK);
        using var retry = await customer.PostApiAsync("/orders", request, idempotencyKey: key);

        retry.StatusCode.ShouldBe(HttpStatusCode.Created);
        retry.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        (await StockAsync(product)).ShouldBe(8);
    }

    [Fact]
    public async Task ExpiredKey_CountsAsNew()
    {
        var product = await SeedProductAsync(stock: 15);
        var key = NewKey();
        var request = OrderFor(TestUsers.CustomerA, (product, 2));
        using (var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA))
        {
            await CreateWithKeyAsync(client, key, request);
        }

        Factory.Clock.Advance(TimeSpan.FromHours(23));
        using (var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA))
        {
            using var stillRemembered = await client.PostApiAsync("/orders", request, idempotencyKey: key);
            stillRemembered.Headers.Contains("Idempotent-Replayed").ShouldBeTrue();
        }

        Factory.Clock.Advance(TimeSpan.FromHours(2));
        using (var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA))
        {
            using var afterExpiry = await client.PostApiAsync("/orders", request, idempotencyKey: key);
            afterExpiry.StatusCode.ShouldBe(HttpStatusCode.Created);
            afterExpiry.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        }

        (await CountAsync("oms.orders")).ShouldBe(2);
        (await CountAsync("oms.idempotency_records")).ShouldBe(1);
        (await StockAsync(product)).ShouldBe(11);
    }

    [Fact]
    public async Task SameKey_OnDifferentOperationsOrUsers_DoesNotCollide()
    {
        var product = await SeedProductAsync(stock: 15);
        using var superAdmin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        using var customerA = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var customerB = await Factory.CreateClientAsAsync(TestUsers.CustomerB);
        var key = NewKey();

        var forA = await CreateWithKeyAsync(customerA, key, OrderFor(TestUsers.CustomerA, (product, 1)));
        var forB = await CreateWithKeyAsync(customerB, key, OrderFor(TestUsers.CustomerB, (product, 1)));
        var bySuperAdmin = await CreateWithKeyAsync(superAdmin, key, OrderFor(TestUsers.CustomerA, (product, 1)));
        using var restock = await superAdmin.PostApiAsync($"/products/{product}/restock", new RestockProductRequest(5), idempotencyKey: key);
        using var cancel = await superAdmin.PostApiAsync($"/orders/{bySuperAdmin.Id}/cancel", idempotencyKey: key);

        new[] { forA.Id, forB.Id, bySuperAdmin.Id }.Distinct().Count().ShouldBe(3);
        forB.CustomerId.ShouldBe(TestUsers.CustomerB.Id);
        restock.StatusCode.ShouldBe(HttpStatusCode.OK);
        restock.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        cancel.StatusCode.ShouldBe(HttpStatusCode.OK);
        cancel.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        (await StockAsync(product)).ShouldBe(15 - 3 + 5 + 1);
        (await CountAsync("oms.idempotency_records")).ShouldBe(5);
    }

    [Fact]
    public async Task Restock_Retried_AddsTheStockOnce()
    {
        var product = await SeedProductAsync(stock: 10);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        var key = NewKey();

        using var first = await warehouse.PostApiAsync($"/products/{product}/restock", new RestockProductRequest(5), idempotencyKey: key);
        using var retry = await warehouse.PostApiAsync($"/products/{product}/restock", new RestockProductRequest(5), idempotencyKey: key);

        (await first.ReadAsync<ProductResponse>()).StockQuantity.ShouldBe(15);
        (await retry.ReadAsync<ProductResponse>()).StockQuantity.ShouldBe(15);
        retry.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        retry.Headers.ETag.ShouldBe(first.Headers.ETag);
        (await StockAsync(product)).ShouldBe(15);
        await warehouse.PostApiAsync($"/products/{product}/restock", new RestockProductRequest(6), idempotencyKey: key)
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        await warehouse.PostApiAsync($"/products/{Guid.NewGuid()}/restock", new RestockProductRequest(5), idempotencyKey: key)
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.ProductNotFound);
    }

    [Fact]
    public async Task StatusChangeAndCancel_Retried_HappenOnce()
    {
        var product = await SeedProductAsync(stock: 10);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        var order = await CreateOrderAsync(admin, TestUsers.CustomerA, (product, 4));
        var (confirmKey, cancelKey) = (NewKey(), NewKey());
        var confirm = new UpdateOrderStatusRequest(OrderStatuses.Confirmed);

        using var confirmed = await admin.PatchApiAsync($"/orders/{order.Id}/status", confirm, idempotencyKey: confirmKey);
        using var confirmedAgain = await admin.PatchApiAsync($"/orders/{order.Id}/status", confirm, idempotencyKey: confirmKey);
        using var cancelled = await admin.PostApiAsync($"/orders/{order.Id}/cancel", idempotencyKey: cancelKey);
        using var cancelledAgain = await admin.PostApiAsync($"/orders/{order.Id}/cancel", idempotencyKey: cancelKey);

        // Without the key the second confirm would be an invalid transition and the second cancel a 422.
        confirmedAgain.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await confirmedAgain.Content.ReadAsStringAsync(Ct)).ShouldBe(await confirmed.Content.ReadAsStringAsync(Ct));
        cancelledAgain.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await cancelledAgain.ReadAsync<OrderResponse>()).Version.ShouldBe((await cancelled.ReadAsync<OrderResponse>()).Version);
        cancelledAgain.Headers.ETag.ShouldBe(cancelled.Headers.ETag);
        (await HistoryAsync(admin, order.Id)).Count.ShouldBe(3);
        (await StockAsync(product)).ShouldBe(10);

        // One key is one status change of this order, whichever endpoint is used.
        await admin.PatchApiAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatuses.Cancelled), idempotencyKey: cancelKey)
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
    }

    private static async Task<OrderResponse> CreateWithKeyAsync(HttpClient client, string key, CreateOrderRequest request)
    {
        using var response = await client.PostApiAsync("/orders", request, idempotencyKey: key);
        response.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        return await response.ReadAsync<OrderResponse>(HttpStatusCode.Created);
    }
}
