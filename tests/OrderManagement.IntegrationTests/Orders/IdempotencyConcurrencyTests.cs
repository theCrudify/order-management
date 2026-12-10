using System.Globalization;
using System.Net;
using System.Text.Json;
using Npgsql;
using OrderManagement.Common.Application.Idempotency;
using OrderManagement.Contracts.Orders;
using OrderManagement.Contracts.Products;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>
/// Scenario C of the brief: two POST /orders with the same Idempotency-Key arrive before either has
/// committed. The key is claimed by a primary-key insert inside the order's own transaction, so the second
/// request waits for the first and then answers with the first one's order.
/// </summary>
[Collection(ApiTests.Name)]
[Trait("Category", "Concurrency")]
public sealed class IdempotencyConcurrencyTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    [Fact]
    public async Task ScenarioC_TwoRequestsWithTheSameKey_CreateOneOrder()
    {
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        for (var round = 1; round <= 20; round++)
        {
            var product = await SeedProductAsync(stock: 15);
            var key = Guid.NewGuid().ToString();
            var request = OrderFor(TestUsers.CustomerA, (product, 10));

            var responses = await ConcurrentRunner.RunAsync(2, _ => client.PostApiAsync("/orders", request, idempotencyKey: key));

            var orders = new List<OrderResponse>();
            foreach (var response in responses)
            {
                orders.Add(await response.ReadAsync<OrderResponse>(HttpStatusCode.Created));
            }

            orders[0].Id.ShouldBe(orders[1].Id, $"round {round}");
            responses.Count(r => r.Headers.Contains("Idempotent-Replayed")).ShouldBe(1, $"round {round}");
            (await CountAsync($"oms.order_items WHERE product_id = '{product}'")).ShouldBe(1, $"round {round}");
            (await StockAsync(product)).ShouldBe(5, $"round {round}");
            Dispose(responses);
        }

        (await CountAsync("oms.orders")).ShouldBe(20);
    }

    [Fact]
    public async Task ScenarioC_TwentyRequestsWithTheSameKey_CreateOneOrder()
    {
        var product = await SeedProductAsync(stock: 15);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var key = Guid.NewGuid().ToString();
        var request = OrderFor(TestUsers.CustomerA, (product, 10));

        var responses = await ConcurrentRunner.RunAsync(20, _ => client.PostApiAsync("/orders", request, idempotencyKey: key));

        var ids = new HashSet<Guid>();
        foreach (var response in responses)
        {
            ids.Add((await response.ReadAsync<OrderResponse>(HttpStatusCode.Created)).Id);
        }

        ids.Count.ShouldBe(1);
        responses.Count(r => r.Headers.Contains("Idempotent-Replayed")).ShouldBe(19);
        (await CountAsync("oms.orders")).ShouldBe(1);
        (await StockAsync(product)).ShouldBe(5);
        Dispose(responses);
    }

    [Fact]
    public async Task SameKeyWithDifferentRequestsAtOnce_OneIsCreated_TheOtherIs422()
    {
        var product = await SeedProductAsync(stock: 15);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var key = Guid.NewGuid().ToString();

        var responses = await ConcurrentRunner.RunAsync(
            2, i => client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, i + 1)), idempotencyKey: key));

        var created = responses.Single(r => r.StatusCode == HttpStatusCode.Created);
        await responses.Single(r => r != created).ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        var quantity = (await created.ReadAsync<OrderResponse>(HttpStatusCode.Created)).Items.Single().Quantity;
        (await CountAsync("oms.orders")).ShouldBe(1);
        (await StockAsync(product)).ShouldBe(15 - quantity);
        Dispose(responses);
    }

    [Fact]
    public async Task WhenTheFirstRequestFails_TheWaitingOneRunsOnItsOwn_AndNoKeyIsKept()
    {
        var product = await SeedProductAsync(stock: 5);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var key = Guid.NewGuid().ToString();
        var request = OrderFor(TestUsers.CustomerA, (product, 10));

        var responses = await ConcurrentRunner.RunAsync(2, _ => client.PostApiAsync("/orders", request, idempotencyKey: key));

        foreach (var response in responses)
        {
            await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.InsufficientStock);
        }

        (await CountAsync("oms.idempotency_records")).ShouldBe(0);
        (await CountAsync("oms.orders")).ShouldBe(0);
        (await StockAsync(product)).ShouldBe(5);
        Dispose(responses);
    }

    /// <summary>
    /// The race without luck: a transaction that holds the key is kept open by the test, so the request is
    /// certain to arrive "before the other one commits".
    /// </summary>
    [Fact]
    public async Task ScenarioC_Deterministic_TheSecondRequestWaitsForTheFirstToCommit_ThenReplays()
    {
        var product = await SeedProductAsync(stock: 15);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var key = Guid.NewGuid().ToString();
        var request = OrderFor(TestUsers.CustomerA, (product, 10));
        var scope = $"orders.create:{TestUsers.CustomerA.Id}";
        var firstRequestsOrder = new OrderResponse(
            Guid.NewGuid(), "ORD-000777", TestUsers.CustomerA.Id, OrderStatuses.Pending, Address, [], 0m, 1,
            Factory.Clock.GetUtcNow(), Factory.Clock.GetUtcNow(), null, null, []);

        await using var connection = new NpgsqlConnection(Factory.Database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var firstRequest = await connection.BeginTransactionAsync(Ct);
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO oms.idempotency_records
                (scope, key, request_hash, status, response_status_code, response_body, resource_id, location, etag, created_at, expires_at)
            VALUES (@scope, @key, @hash, 'Completed', 201, @body::jsonb, @id, @location, '"1"', @now, @expires)
            """,
            connection,
            firstRequest))
        {
            insert.Parameters.AddWithValue("scope", scope);
            insert.Parameters.AddWithValue("key", key);
            insert.Parameters.AddWithValue("hash", RequestHasher.Compute(scope, request));
            insert.Parameters.AddWithValue("body", JsonSerializer.Serialize(firstRequestsOrder, JsonSerializerOptions.Web));
            insert.Parameters.AddWithValue("id", firstRequestsOrder.Id);
            insert.Parameters.AddWithValue("location", string.Create(CultureInfo.InvariantCulture, $"/orders/{firstRequestsOrder.Id}"));
            insert.Parameters.AddWithValue("now", Factory.Clock.GetUtcNow());
            insert.Parameters.AddWithValue("expires", Factory.Clock.GetUtcNow().AddDays(1));
            await insert.ExecuteNonQueryAsync(Ct);
        }

        var second = client.PostApiAsync("/orders", request, idempotencyKey: key);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        second.IsCompleted.ShouldBeFalse("the second request must wait while the first one is still in flight");

        await firstRequest.CommitAsync(Ct);
        using var response = await second;

        (await response.ReadAsync<OrderResponse>(HttpStatusCode.Created)).Id.ShouldBe(firstRequestsOrder.Id);
        response.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        response.Headers.Location!.ToString().ShouldBe($"/orders/{firstRequestsOrder.Id}");
        (await CountAsync("oms.orders")).ShouldBe(0);
        (await StockAsync(product)).ShouldBe(15);
    }

    [Fact]
    public async Task SameKeyFromTwoUsersAtOnce_GivesEachTheirOwnOrder()
    {
        var product = await SeedProductAsync(stock: 15);
        using var customerA = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var customerB = await Factory.CreateClientAsAsync(TestUsers.CustomerB);
        var key = Guid.NewGuid().ToString();

        var responses = await ConcurrentRunner.RunAsync(2, i => i == 0
            ? customerA.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 2)), idempotencyKey: key)
            : customerB.PostApiAsync("/orders", OrderFor(TestUsers.CustomerB, (product, 2)), idempotencyKey: key));

        var forA = await responses[0].ReadAsync<OrderResponse>(HttpStatusCode.Created);
        var forB = await responses[1].ReadAsync<OrderResponse>(HttpStatusCode.Created);
        forA.CustomerId.ShouldBe(TestUsers.CustomerA.Id);
        forB.CustomerId.ShouldBe(TestUsers.CustomerB.Id);
        forA.Id.ShouldNotBe(forB.Id);
        responses.ShouldAllBe(r => !r.Headers.Contains("Idempotent-Replayed"));
        (await StockAsync(product)).ShouldBe(11);
        Dispose(responses);
    }

    [Fact]
    public async Task TenRestocksWithTheSameKey_AddTheStockOnce()
    {
        var product = await SeedProductAsync(stock: 10);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        var key = Guid.NewGuid().ToString();

        var responses = await ConcurrentRunner.RunAsync(
            10, _ => warehouse.PostApiAsync($"/products/{product}/restock", new RestockProductRequest(5), idempotencyKey: key));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        responses.Count(r => r.Headers.Contains("Idempotent-Replayed")).ShouldBe(9);
        (await StockAsync(product)).ShouldBe(15);
        Dispose(responses);
    }

    private static void Dispose(IEnumerable<HttpResponseMessage> responses)
    {
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
