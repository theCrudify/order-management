using System.Net;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Contracts.Products;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.IntegrationTests.Database;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

[Collection(ApiTests.Name)]
public sealed class OrderEndpointsTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    [Fact]
    public async Task Create_ReducesStock_SnapshotsPrice_AndStartsHistory()
    {
        var rice = await SeedProductAsync(stock: 15, "Beras");
        var sugar = await SeedProductAsync(stock: 8, "Gula");
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        using var response = await client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (sugar, 3), (rice, 10)));
        var order = await response.ReadAsync<OrderResponse>(HttpStatusCode.Created);

        order.Status.ShouldBe(OrderStatuses.Pending);
        order.OrderNumber.ShouldMatch("^ORD-[0-9]{6}$");
        order.TotalAmount.ShouldBe(13 * UnitPrice);
        order.Version.ShouldBe(1);
        order.Items.Select(i => (i.ProductName, i.Quantity, i.UnitPrice, i.LineTotal)).ShouldBe([("Beras", 10, UnitPrice, 10 * UnitPrice), ("Gula", 3, UnitPrice, 3 * UnitPrice)]);
        response.Headers.Location!.ToString().ShouldBe($"/orders/{order.Id}");
        response.Headers.ETag!.Tag.ShouldBe("\"1\"");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await StockAsync(rice)).ShouldBe(5);
        (await StockAsync(sugar)).ShouldBe(5);

        using var historyResponse = await client.GetApiAsync($"/orders/{order.Id}/history");
        var entry = (await historyResponse.ReadAsync<List<OrderStatusHistoryResponse>>()).ShouldHaveSingleItem();
        entry.ShouldSatisfyAllConditions(
            () => entry.FromStatus.ShouldBeNull(),
            () => entry.ToStatus.ShouldBe(OrderStatuses.Pending),
            () => entry.ChangedBy.ShouldBe(TestUsers.CustomerA.FullName));

        // A later price change must not rewrite what the customer agreed to pay.
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        await warehouse.PutApiAsync($"/products/{rice}", new UpdateProductRequest("Beras", 9999m)).ShouldBeAsync(HttpStatusCode.OK);
        using var reread = await client.GetApiAsync($"/orders/{order.Id}");
        (await reread.ReadAsync<OrderResponse>()).ShouldBeEquivalentTo(order);
        AllLoggedText().ShouldContain("OrderCreated");
    }

    [Fact]
    public async Task Create_InsufficientStock_Is422_AndNoStockMovesAtAll()
    {
        var plenty = await SeedProductAsync(stock: 10);
        var scarce = await SeedProductAsync(stock: 3);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        // Whichever product is deducted first, the whole order must be undone.
        var problem = await client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (plenty, 5), (scarce, 4)))
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.InsufficientStock);

        var meta = problem.GetProperty("meta");
        meta.GetProperty("productId").GetGuid().ShouldBe(scarce);
        meta.GetProperty("requested").GetInt32().ShouldBe(4);
        meta.GetProperty("available").GetInt32().ShouldBe(3);
        (await StockAsync(plenty)).ShouldBe(10);
        (await StockAsync(scarce)).ShouldBe(3);
        (await CountAsync("oms.orders")).ShouldBe(0);
        AllLoggedText().ShouldContain("StockInsufficient");
    }

    [Fact]
    public async Task Create_UnknownProduct_Is404_AndNoStockMoves()
    {
        var known = await SeedProductAsync(stock: 10);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        await client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (known, 1), (Guid.NewGuid(), 1)))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.ProductNotFound);
        await client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (known, 1), (Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"), 1)))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.ProductNotFound);

        (await StockAsync(known)).ShouldBe(10);
    }

    [Fact]
    public async Task Create_ExactlyTheRemainingStock_Succeeds_AndTheNextOrderIsRefused()
    {
        var product = await SeedProductAsync(stock: 4);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        await CreateOrderAsync(client, TestUsers.CustomerA, (product, 4));

        (await StockAsync(product)).ShouldBe(0);
        await client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 1)))
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.InsufficientStock);
    }

    [Fact]
    public async Task Create_InvalidBody_Is400_NamingEachField()
    {
        var product = await SeedProductAsync(stock: 10);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        var problem = await client.PostApiAsync("/orders", new CreateOrderRequest(TestUsers.CustomerA.Id, [new(product, 0)], "   "))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        problem.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order().ShouldBe(["items[0].quantity", "shippingAddress"]);

        var duplicate = await client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 1), (product, 2)))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        duplicate.GetProperty("errors").GetProperty("items")[0].GetString()!.ShouldContain("only once");

        await client.PostApiAsync("/orders", new { customerId = TestUsers.CustomerA.Id, shippingAddress = Address })
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        using var malformed = await client.SendAsync(HttpMethod.Post, "/orders", "not an object");
        await malformed.ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.MalformedRequest);
        (await StockAsync(product)).ShouldBe(10);
    }

    [Fact]
    public async Task Get_UnknownOrder_Is404()
    {
        using var client = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        await client.GetApiAsync($"/orders/{Guid.NewGuid()}").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.OrderNotFound);
        await client.GetApiAsync($"/orders/{Guid.NewGuid()}/history").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.OrderNotFound);
        await client.GetApiAsync("/orders/not-a-guid").ShouldBeProblemAsync(HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task List_FiltersByStatusCustomerAndDateRange_AloneAndCombined()
    {
        var january = new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
        var a = TestUsers.CustomerA.Id;
        var b = TestUsers.CustomerB.Id;
        var (o1, o2, o3, o4, o5) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Factory.Database.InsertOrderAsync(o1, Ct, "Pending", a, january);
        await Factory.Database.InsertOrderAsync(o2, Ct, "Shipped", a, january.AddDays(16).AddHours(13));     // 31 Jan, 23:00
        await Factory.Database.InsertOrderAsync(o3, Ct, "Pending", b, january.AddDays(17));                  // 1 Feb
        await Factory.Database.InsertOrderAsync(o4, Ct, "Cancelled", b, january.AddDays(40));
        await Factory.Database.InsertOrderAsync(o5, Ct, "Pending", a, january.AddDays(-30));
        using var client = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        (await IdsAsync(client, "?status=Pending")).ShouldBe([o3, o1, o5]);
        (await IdsAsync(client, "?status=cancelled")).ShouldBe([o4]);
        (await IdsAsync(client, $"?customerId={b}")).ShouldBe([o4, o3]);
        (await IdsAsync(client, "?fromDate=2026-01-01T00:00:00Z&toDate=2026-01-31T00:00:00Z")).ShouldBe([o2, o1]);
        (await IdsAsync(client, "?fromDate=2026-01-15T10:00:00Z&toDate=2026-01-15T10:00:00Z")).ShouldBe([o1]);
        (await IdsAsync(client, "?fromDate=2026-02-01T00:00:00Z")).ShouldBe([o4, o3]);
        (await IdsAsync(client, "?toDate=2025-12-31T00:00:00Z")).ShouldBe([o5]);
        (await IdsAsync(client, $"?status=Pending&customerId={a}&fromDate=2026-01-01T00:00:00Z&toDate=2026-12-31T00:00:00Z")).ShouldBe([o1]);
        (await IdsAsync(client, "?status=Delivered")).ShouldBeEmpty();
        (await IdsAsync(client, "?sortDir=asc")).ShouldBe([o5, o1, o2, o3, o4]);

        await client.GetApiAsync("/orders?status=Unknown").ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await client.GetApiAsync("/orders?fromDate=2026-02-01T00:00:00Z&toDate=2026-01-01T00:00:00Z").ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await client.GetApiAsync("/orders?pageSize=101").ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await client.GetApiAsync("/orders?sortBy=shippingAddress").ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await client.GetApiAsync("/orders?fromDate=yesterday").ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.MalformedRequest);
    }

    [Fact]
    public async Task List_PagesThroughEveryOrderExactlyOnce_EvenWhenSortValuesTie()
    {
        var sameInstant = new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);
        var expected = new List<Guid>();
        for (var i = 0; i < 23; i++)
        {
            var id = Guid.NewGuid();
            expected.Add(id);
            await Factory.Database.InsertOrderAsync(id, Ct, customerId: TestUsers.CustomerA.Id, createdAt: sameInstant, total: i % 3);
        }

        using var client = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        foreach (var sort in new[] { string.Empty, "&sortBy=totalAmount&sortDir=asc", "&sortBy=orderNumber&sortDir=desc" })
        {
            var seen = new List<Guid>();
            for (var page = 1; page <= 3; page++)
            {
                using var response = await client.GetApiAsync($"/orders?page={page}&pageSize=10{sort}");
                var body = await response.ReadAsync<PagedResponse<OrderListItemResponse>>();
                body.TotalItems.ShouldBe(23);
                body.TotalPages.ShouldBe(3);
                seen.AddRange(body.Items.Select(o => o.Id));
            }

            seen.Count.ShouldBe(23);
            seen.ShouldBe(expected, ignoreOrder: true);
        }

        using var beyond = await client.GetApiAsync("/orders?page=9&pageSize=10");
        (await beyond.ReadAsync<PagedResponse<OrderListItemResponse>>()).Items.ShouldBeEmpty();
    }

    private static async Task<List<Guid>> IdsAsync(HttpClient client, string query)
    {
        using var response = await client.GetApiAsync("/orders" + query);
        return [.. (await response.ReadAsync<PagedResponse<OrderListItemResponse>>()).Items.Select(o => o.Id)];
    }
}
