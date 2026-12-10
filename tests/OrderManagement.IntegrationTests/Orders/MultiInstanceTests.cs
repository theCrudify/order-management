using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Api.BackgroundJobs;
using OrderManagement.Contracts.Auth;
using OrderManagement.Contracts.Orders;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>
/// Scenarios A, B and C again, with the two competing requests sent to two separate instances of the
/// application that share only the database. They pass because nothing about correctness lives in the
/// memory of one process.
/// </summary>
[Collection(ApiTests.Name)]
[Trait("Category", "Concurrency")]
public sealed class MultiInstanceTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    // A second host built from the same configuration: its own services, caches and connection pool.
    private readonly WebApplicationFactory<Program> _secondInstance = factory.WithWebHostBuilder(_ => { });

    public override async ValueTask DisposeAsync()
    {
        await _secondInstance.DisposeAsync();
        await base.DisposeAsync();
    }

    [Fact]
    public async Task ScenarioA_AcrossTwoInstances_ExactlyOneOrderSucceeds()
    {
        using var userA = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var userB = await OnSecondInstanceAsync(TestUsers.CustomerB);

        for (var round = 1; round <= 10; round++)
        {
            var product = await SeedProductAsync(stock: 15);

            var responses = await ConcurrentRunner.RunAsync(2, i => i == 0
                ? userA.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 10)))
                : userB.PostApiAsync("/orders", OrderFor(TestUsers.CustomerB, (product, 10))));

            responses.Select(r => r.StatusCode).Order().ToArray()
                .ShouldBe([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], customMessage: $"round {round}");
            (await StockAsync(product)).ShouldBe(5, $"round {round}");
            Dispose(responses);
        }
    }

    [Fact]
    public async Task ScenarioB_AcrossTwoInstances_ExactlyOneStatusChangeWins()
    {
        using var adminA = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        using var adminB = await OnSecondInstanceAsync(TestUsers.Admin2);

        for (var round = 1; round <= 10; round++)
        {
            var product = await SeedProductAsync(stock: 10);
            var order = await CreateOrderAsync(adminA, TestUsers.CustomerA, (product, 4));
            order = await ChangeStatusAsync(adminA, order.Id, OrderStatuses.Confirmed);
            var etag = $"\"{order.Version}\"";

            var responses = await ConcurrentRunner.RunAsync(2, i => i == 0
                ? adminA.PatchApiAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatuses.Shipped), etag)
                : adminB.SendAsync(HttpMethod.Post, $"/orders/{order.Id}/cancel", ifMatch: etag));

            responses.Select(r => r.StatusCode).Order().ToArray().ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], customMessage: $"round {round}");
            var shipped = responses[0].StatusCode == HttpStatusCode.OK;
            (await StatusInDatabaseAsync(order.Id)).ShouldBe(shipped ? OrderStatuses.Shipped : OrderStatuses.Cancelled);
            (await StockAsync(product)).ShouldBe(shipped ? 6 : 10, $"round {round}");
            Dispose(responses);
        }
    }

    [Fact]
    public async Task ScenarioC_AcrossTwoInstances_TheSameKeyCreatesOneOrder()
    {
        using var first = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var second = await OnSecondInstanceAsync(TestUsers.CustomerA);

        for (var round = 1; round <= 10; round++)
        {
            var product = await SeedProductAsync(stock: 15);
            var key = Guid.NewGuid().ToString();
            var request = OrderFor(TestUsers.CustomerA, (product, 10));

            var responses = await ConcurrentRunner.RunAsync(2, i => (i == 0 ? first : second).PostApiAsync("/orders", request, idempotencyKey: key));

            var firstOrder = await responses[0].ReadAsync<OrderResponse>(HttpStatusCode.Created);
            var secondOrder = await responses[1].ReadAsync<OrderResponse>(HttpStatusCode.Created);
            firstOrder.Id.ShouldBe(secondOrder.Id, $"round {round}");
            responses.Count(r => r.Headers.Contains("Idempotent-Replayed")).ShouldBe(1, $"round {round}");
            (await StockAsync(product)).ShouldBe(5, $"round {round}");
            Dispose(responses);
        }
    }

    [Fact]
    public async Task SessionsAndRevocation_WorkAcrossInstances()
    {
        using var first = Factory.CreateAnonymousClient();
        using var second = _secondInstance.CreateClient();
        var session = await Factory.LoginAsync(TestUsers.CustomerA, first);

        // Signed in on one instance, used and refreshed on the other.
        await second.GetApiAsync("/auth/me", session.AccessToken).ShouldBeAsync(HttpStatusCode.OK);
        using var refreshResponse = await second.PostApiAsync("/auth/refresh", new RefreshRequest(session.RefreshToken));
        var refreshed = await refreshResponse.ReadAsync<AuthResponse>();

        // Signing out everywhere on one instance is seen by the other on the very next request.
        await first.PostApiAsync("/auth/logout-all", bearer: refreshed.AccessToken).ShouldBeAsync(HttpStatusCode.NoContent);
        await second.GetApiAsync("/auth/me", refreshed.AccessToken).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.TokenStale);
    }

    [Fact]
    public async Task Cleanup_OnTwoInstancesAtOnce_DeletesEachRowOnce()
    {
        await Factory.Database.ExecuteAsync(
            """
            INSERT INTO oms.idempotency_records (scope, key, request_hash, status, created_at, expires_at)
            SELECT 'test', 'expired-' || n, repeat('0', 64), 'Completed', now(), now() - interval '1 hour' FROM generate_series(1, 3000) AS n
            """,
            Ct);
        var instances = new[] { Factory.Services, _secondInstance.Services }.Select(s => s.GetRequiredService<ExpiredDataCleanupService>()).ToArray();
        instances[0].ShouldNotBeSameAs(instances[1]);

        var results = await ConcurrentRunner.RunAsync(2, i => instances[i].RunOnceAsync(Ct));

        results.Sum(r => r ?? 0).ShouldBe(3000);
        (await CountAsync("oms.idempotency_records")).ShouldBe(0);
    }

    private async Task<HttpClient> OnSecondInstanceAsync(TestUser user)
    {
        var client = _secondInstance.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await Factory.CreateAccessTokenAsync(user.Id));
        return client;
    }

    private static void Dispose(IEnumerable<HttpResponseMessage> responses)
    {
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
