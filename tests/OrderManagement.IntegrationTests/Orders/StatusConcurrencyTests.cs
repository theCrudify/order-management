using System.Net;
using OrderManagement.Contracts.Orders;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>
/// Scenario B of the brief: two admins change the same Confirmed order at once, one to Shipped, one to
/// Cancelled. The update carries the version that was read, so only one of them can match the row.
/// </summary>
[Collection(ApiTests.Name)]
[Trait("Category", "Concurrency")]
public sealed class StatusConcurrencyTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    private const int InitialStock = 10;
    private const int Ordered = 4;

    [Fact]
    public async Task ScenarioB_ShipAndCancelAtTheSameTime_ExactlyOneWins_TheOtherGets409()
    {
        var product = await SeedProductAsync(InitialStock);
        using var adminA = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        using var adminB = await Factory.CreateClientAsAsync(TestUsers.Admin2);
        var shipWins = 0;

        for (var round = 1; round <= 20; round++)
        {
            var order = await ConfirmedOrderAsync(adminA, product);
            var etag = $"\"{order.Version}\"";

            var responses = await ConcurrentRunner.RunAsync(2, i => i == 0
                ? adminA.PatchApiAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatuses.Shipped), etag)
                : adminB.SendAsync(HttpMethod.Post, $"/orders/{order.Id}/cancel", ifMatch: etag));

            var shipped = responses[0].StatusCode == HttpStatusCode.OK;
            var (winner, loser) = shipped ? (responses[0], responses[1]) : (responses[1], responses[0]);
            var (winnerName, winnerStatus) = shipped
                ? (TestUsers.Admin1.FullName, OrderStatuses.Shipped)
                : (TestUsers.Admin2.FullName, OrderStatuses.Cancelled);
            winner.StatusCode.ShouldBe(HttpStatusCode.OK, $"round {round}");
            var conflict = await loser.ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
            conflict.GetProperty("meta").GetProperty("currentStatus").GetString().ShouldBe(winnerStatus);
            conflict.GetProperty("meta").GetProperty("lastChangedBy").GetString().ShouldBe(winnerName);

            (await StatusInDatabaseAsync(order.Id)).ShouldBe(winnerStatus);
            var history = await HistoryAsync(adminA, order.Id);
            history.Count.ShouldBe(3, $"round {round}");
            history[^1].ChangedBy.ShouldBe(winnerName);

            // Cancelled gives the four units back exactly once; Shipped keeps them.
            await AssertStockAddsUpAsync(product, InitialStock);
            if (!shipped)
            {
                (await StockAsync(product)).ShouldBe(InitialStock - (shipWins * Ordered), $"round {round}");
            }

            shipWins += shipped ? 1 : 0;
            Dispose(responses);
            if (InitialStock - (shipWins * Ordered) < Ordered)
            {
                await Factory.Database.ExecuteAsync($"UPDATE oms.orders SET status = 'Cancelled' WHERE status = 'Shipped'", Ct);
                await Factory.Database.ExecuteAsync($"UPDATE oms.products SET stock_quantity = {InitialStock} WHERE id = '{product}'", Ct);
                shipWins = 0;
            }
        }
    }

    [Fact]
    public async Task ScenarioB_WithoutIfMatch_StillLetsOnlyOneWin()
    {
        using var adminA = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        using var adminB = await Factory.CreateClientAsAsync(TestUsers.Admin2);

        for (var round = 1; round <= 20; round++)
        {
            var product = await SeedProductAsync(InitialStock);
            var order = await ConfirmedOrderAsync(adminA, product);

            var responses = await ConcurrentRunner.RunAsync(2, i => i == 0
                ? adminA.PatchApiAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatuses.Shipped))
                : adminB.PostApiAsync($"/orders/{order.Id}/cancel"));

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1, $"round {round}");

            // The loser either lost the write (409) or already saw the new status and broke a rule of the brief (422).
            responses.Single(r => r.StatusCode != HttpStatusCode.OK).StatusCode
                .ShouldBeOneOf(HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity);
            var shipped = responses[0].StatusCode == HttpStatusCode.OK;
            (await StatusInDatabaseAsync(order.Id)).ShouldBe(shipped ? OrderStatuses.Shipped : OrderStatuses.Cancelled);
            (await StockAsync(product)).ShouldBe(shipped ? InitialStock - Ordered : InitialStock, $"round {round}");
            (await HistoryAsync(adminA, order.Id)).Count.ShouldBe(3);
            Dispose(responses);
        }
    }

    [Fact]
    public async Task TenCancelsAtOnce_ReturnTheStockExactlyOnce()
    {
        var product = await SeedProductAsync(InitialStock);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        var order = await CreateOrderAsync(customer, TestUsers.CustomerA, (product, Ordered));

        var responses = await ConcurrentRunner.RunAsync(10, _ => customer.PostApiAsync($"/orders/{order.Id}/cancel"));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        responses.Where(r => r.StatusCode != HttpStatusCode.OK)
            .ShouldAllBe(r => r.StatusCode == HttpStatusCode.Conflict || r.StatusCode == HttpStatusCode.UnprocessableEntity);
        (await StockAsync(product)).ShouldBe(InitialStock);
        (await HistoryAsync(customer, order.Id)).Count.ShouldBe(2);
        await AssertStockAddsUpAsync(product, InitialStock);
        Dispose(responses);
    }

    [Fact]
    public async Task CancellingWhileOthersOrderTheSameProduct_KeepsTheStockConsistent()
    {
        var product = await SeedProductAsync(InitialStock);
        using var customerA = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var customerB = await Factory.CreateClientAsAsync(TestUsers.CustomerB);
        var first = await CreateOrderAsync(customerA, TestUsers.CustomerA, (product, 4));
        var second = await CreateOrderAsync(customerA, TestUsers.CustomerA, (product, 4));

        // Two units are left; each cancel frees four more while six orders of two compete for them.
        var responses = await ConcurrentRunner.RunAsync(8, i => i switch
        {
            0 => customerA.PostApiAsync($"/orders/{first.Id}/cancel"),
            1 => customerA.PostApiAsync($"/orders/{second.Id}/cancel"),
            _ => customerB.PostApiAsync("/orders", OrderFor(TestUsers.CustomerB, (product, 2))),
        });

        responses[0].StatusCode.ShouldBe(HttpStatusCode.OK);
        responses[1].StatusCode.ShouldBe(HttpStatusCode.OK);
        var created = responses.Skip(2).Count(r => r.StatusCode == HttpStatusCode.Created);
        responses.Skip(2).Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity).ShouldBe(6 - created);
        created.ShouldBeInRange(1, 5);
        (await StockAsync(product)).ShouldBe(InitialStock - (created * 2));
        await AssertStockAddsUpAsync(product, InitialStock);
        Dispose(responses);
    }

    private static async Task<OrderResponse> ConfirmedOrderAsync(HttpClient admin, Guid product)
    {
        var order = await CreateOrderAsync(admin, TestUsers.CustomerA, (product, Ordered));
        return await ChangeStatusAsync(admin, order.Id, OrderStatuses.Confirmed);
    }

    private static void Dispose(IEnumerable<HttpResponseMessage> responses)
    {
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
