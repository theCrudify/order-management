using System.Net;
using System.Net.Http.Json;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Contracts.Products;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>Race conditions beyond scenarios A, B and C of the brief.</summary>
[Collection(ApiTests.Name)]
[Trait("Category", "Concurrency")]
public sealed class OtherRaceConditionTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    [Fact]
    public async Task RestockingWhileOrdering_LosesNoUnit()
    {
        var product = await SeedProductAsync(stock: 10);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);

        var responses = await ConcurrentRunner.RunAsync(50, i => i % 2 == 0
            ? customer.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 1)))
            : warehouse.PostApiAsync($"/products/{product}/restock", new RestockProductRequest(1)));

        var restocks = responses.Where((_, i) => i % 2 == 1).ToList();
        var orders = responses.Where((_, i) => i % 2 == 0).ToList();
        restocks.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        orders.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created || r.StatusCode == HttpStatusCode.UnprocessableEntity);
        var created = orders.Count(r => r.StatusCode == HttpStatusCode.Created);
        created.ShouldBeGreaterThanOrEqualTo(10);
        (await StockAsync(product)).ShouldBe(10 + 25 - created);
        await AssertStockAddsUpAsync(product, initialStock: 10 + 25);
        Dispose(responses);
    }

    [Fact]
    public async Task ChangingThePriceWhileOrdering_GivesEachOrderOnePriceThatAddsUp()
    {
        var product = await SeedProductAsync(stock: 1000, "Kopi");
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);

        var responses = await ConcurrentRunner.RunAsync(30, i => i % 3 == 0
            ? warehouse.PutApiAsync($"/products/{product}", new UpdateProductRequest("Kopi", 2500m))
            : customer.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 3))));

        foreach (var response in responses.Where((_, i) => i % 3 != 0))
        {
            var order = await response.ReadAsync<OrderResponse>(HttpStatusCode.Created);
            var item = order.Items.ShouldHaveSingleItem();
            item.UnitPrice.ShouldBeOneOf(UnitPrice, 2500m);
            item.LineTotal.ShouldBe(item.UnitPrice * 3);
            order.TotalAmount.ShouldBe(item.LineTotal);
        }

        (await CountAsync("oms.orders o WHERE o.total_amount <> (SELECT sum(i.line_total) FROM oms.order_items i WHERE i.order_id = o.id)")).ShouldBe(0);
        (await CountAsync("oms.order_items WHERE line_total <> unit_price * quantity")).ShouldBe(0);
        Dispose(responses);
    }

    [Fact]
    public async Task FiftyOrdersAtOnce_GetFiftyDifferentOrderNumbers()
    {
        var product = await SeedProductAsync(stock: 1000);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        var responses = await ConcurrentRunner.RunAsync(50, _ => customer.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 1))));

        var numbers = new List<string>();
        foreach (var response in responses)
        {
            numbers.Add((await response.ReadAsync<OrderResponse>(HttpStatusCode.Created)).OrderNumber);
        }

        numbers.Distinct(StringComparer.Ordinal).Count().ShouldBe(50);
        (await CountAsync("(SELECT order_number FROM oms.orders GROUP BY order_number HAVING count(*) > 1) duplicates")).ShouldBe(0);
        Dispose(responses);
    }

    [Fact]
    public async Task TwoHundredRequestsAtOnce_LeaveTheConnectionPoolHealthy()
    {
        var product = await SeedProductAsync(stock: 1000);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var anonymous = Factory.CreateAnonymousClient();

        var responses = await ConcurrentRunner.RunAsync(200, i => i % 4 == 0
            ? customer.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 1)))
            : customer.GetApiAsync("/orders?pageSize=5"));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.Created);
        await anonymous.GetApiAsync("/health/ready").ShouldBeAsync(HttpStatusCode.OK);
        (await StockAsync(product)).ShouldBe(1000 - 50);
        Dispose(responses);
    }

    [Fact]
    public async Task RequestsAbandonedByTheClient_NeverLeaveStockTakenWithoutAnOrder()
    {
        var product = await SeedProductAsync(stock: 1000);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var impatient = new CancellationTokenSource();

        var attempts = Enumerable.Range(0, 40).Select(async i =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/orders", UriKind.Relative))
            {
                Content = JsonContent.Create(OrderFor(TestUsers.CustomerA, (product, 2))),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            try
            {
                using var response = await customer.SendAsync(request, impatient.Token);
                return response.StatusCode == HttpStatusCode.Created;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }).ToList();
        impatient.CancelAfter(TimeSpan.FromMilliseconds(15));
        await Task.WhenAll(attempts);

        // Whatever the server was still doing for the abandoned requests has either committed whole or rolled back whole.
        await WaitForIdleDatabaseAsync();
        var orders = await CountAsync("oms.orders");
        (await StockAsync(product)).ShouldBe(1000 - (int)(orders * 2));
        await AssertStockAddsUpAsync(product, initialStock: 1000);
        using var list = await customer.GetApiAsync("/orders?pageSize=1");
        (await list.ReadAsync<PagedResponse<OrderListItemResponse>>()).TotalItems.ShouldBe(orders);
    }

    private async Task WaitForIdleDatabaseAsync()
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var busy = await CountAsync("pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid() AND state <> 'idle'");
            if (busy == 0)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
        }
    }

    private static void Dispose(IEnumerable<HttpResponseMessage> responses)
    {
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
