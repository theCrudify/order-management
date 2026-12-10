using System.Net;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>
/// Scenario A of the brief: concurrent orders against limited stock. Stock is taken with one conditional
/// UPDATE per product, so no interleaving of requests can sell more than there is.
/// </summary>
[Collection(ApiTests.Name)]
[Trait("Category", "Concurrency")]
public sealed class StockConcurrencyTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    [Fact]
    public async Task ScenarioA_Stock15_TwoUsersOrderTenEach_ExactlyOneSucceeds()
    {
        using var userA = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var userB = await Factory.CreateClientAsAsync(TestUsers.CustomerB);

        // Repeated, because a race that is only usually handled would pass a single run.
        for (var round = 1; round <= 20; round++)
        {
            var productX = await SeedProductAsync(stock: 15);

            var responses = await ConcurrentRunner.RunAsync(2, i => i == 0
                ? userA.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (productX, 10)))
                : userB.PostApiAsync("/orders", OrderFor(TestUsers.CustomerB, (productX, 10))));

            responses.Select(r => r.StatusCode).Order().ToArray().ShouldBe([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], customMessage: $"round {round}");
            await responses.Single(r => r.StatusCode == HttpStatusCode.UnprocessableEntity)
                .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.InsufficientStock);
            (await StockAsync(productX)).ShouldBe(5, $"round {round}");
            (await CountAsync($"oms.order_items WHERE product_id = '{productX}'")).ShouldBe(1, $"round {round}");
            Dispose(responses);
        }

        (await CountAsync("oms.orders")).ShouldBe(20);
        await AssertStockNeverNegativeAsync();
    }

    [Fact]
    public async Task FiftyOrdersForTwentyUnits_SellExactlyTwenty()
    {
        var product = await SeedProductAsync(stock: 20);
        using var userA = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var userB = await Factory.CreateClientAsAsync(TestUsers.CustomerB);

        var responses = await ConcurrentRunner.RunAsync(50, i => i % 2 == 0
            ? userA.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 1)))
            : userB.PostApiAsync("/orders", OrderFor(TestUsers.CustomerB, (product, 1))));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(20);
        responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity).ShouldBe(30);
        (await StockAsync(product)).ShouldBe(0);
        (await Factory.Database.ScalarAsync<long>($"SELECT sum(quantity) FROM oms.order_items WHERE product_id = '{product}'", Ct)).ShouldBe(20);
        await AssertStockNeverNegativeAsync();
        Dispose(responses);
    }

    [Fact]
    public async Task OrdersListingTheSameProductsInOppositeOrder_DoNotDeadlock()
    {
        var first = await SeedProductAsync(stock: 1000);
        var second = await SeedProductAsync(stock: 1000);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        var responses = await ConcurrentRunner.RunAsync(30, i => client.PostApiAsync(
            "/orders", i % 2 == 0 ? OrderFor(TestUsers.CustomerA, (first, 2), (second, 3)) : OrderFor(TestUsers.CustomerA, (second, 3), (first, 2))));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created);
        (await StockAsync(first)).ShouldBe(1000 - (30 * 2));
        (await StockAsync(second)).ShouldBe(1000 - (30 * 3));
        AllLoggedText().ShouldNotContain("deadlock");
        Dispose(responses);
    }

    [Fact]
    public async Task ConcurrentOrdersWhereOneItemRunsOut_RollBackTheirOtherItems()
    {
        var plenty = await SeedProductAsync(stock: 100);
        var scarce = await SeedProductAsync(stock: 3);
        using var client = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        var responses = await ConcurrentRunner.RunAsync(10, _ => client.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (plenty, 5), (scarce, 1))));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(3);
        responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity).ShouldBe(7);
        (await StockAsync(scarce)).ShouldBe(0);

        // Only the three orders that went through keep their five units of the other product.
        (await StockAsync(plenty)).ShouldBe(100 - (3 * 5));
        await AssertStockNeverNegativeAsync();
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
