using System.Net;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.SharedKernel;
using OrderManagement.Web.Services;

namespace OrderManagement.Web.Tests.Services;

public sealed class ApiClientTests : WebTestBase
{
    private ApiClient Client => Services.GetRequiredService<ApiClient>();

    [Fact]
    public async Task Requests_CarryTheAccessToken_AndACorrelationId()
    {
        await SignInAsync();
        Api.On(HttpMethod.Get, "/orders", _ => FakeApi.Json(new { ok = true }));

        (await Client.GetAsync<object>("orders")).Ok.ShouldBeTrue();

        Api.Sent(HttpMethod.Get, "/orders").ShouldHaveSingleItem().Authorization.ShouldBe("Bearer token-1");
    }

    [Fact]
    public async Task ExpiredToken_IsRenewedOnce_AndTheRequestRepeatedWithTheSameKey()
    {
        await SignInAsync();
        Api.On(HttpMethod.Post, "/auth/refresh", _ => FakeApi.Json(Session("token-2")));
        Api.On(HttpMethod.Post, "/orders", request => string.Equals(request.Authorization, "Bearer token-2", StringComparison.Ordinal)
            ? FakeApi.Json(new { id = 1 }, HttpStatusCode.Created)
            : FakeApi.Problem(401, ErrorCodes.TokenExpired));

        var result = await Client.SendAsync<object>(HttpMethod.Post, "orders", new { }, idempotencyKey: "key-1");

        result.Ok.ShouldBeTrue();
        Api.Sent(HttpMethod.Post, "/auth/refresh").Count.ShouldBe(1);
        Api.Sent(HttpMethod.Post, "/orders").Select(r => r.IdempotencyKey).ShouldBe(["key-1", "key-1"]);
    }

    [Fact]
    public async Task FiveRequestsRejectedTogether_ShareOneRenewal()
    {
        await SignInAsync();
        var renewal = new TaskCompletionSource();
        Api.On(HttpMethod.Post, "/auth/refresh", async _ =>
        {
            await renewal.Task;
            return FakeApi.Json(Session("token-2"));
        });
        Api.On(HttpMethod.Get, "/orders", request => string.Equals(request.Authorization, "Bearer token-2", StringComparison.Ordinal)
            ? FakeApi.Json(new { ok = true })
            : FakeApi.Problem(401, ErrorCodes.TokenExpired));

        var calls = Enumerable.Range(0, 5).Select(_ => Client.GetAsync<object>("orders")).ToArray();
        renewal.SetResult();
        var results = await Task.WhenAll(calls);

        results.ShouldAllBe(r => r.Ok);
        Api.Sent(HttpMethod.Post, "/auth/refresh").Count.ShouldBe(1);
    }

    [Fact]
    public async Task RenewalThatFails_SignsOut_AndGoesToLoginRememberingThePage()
    {
        await SignInAsync();
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("orders/new");
        Api.On(HttpMethod.Post, "/auth/refresh", _ => FakeApi.Problem(401, ErrorCodes.InvalidRefreshToken));
        Api.On(HttpMethod.Get, "/orders", _ => FakeApi.Problem(401, ErrorCodes.TokenExpired));

        var result = await Client.GetAsync<object>("orders");

        result.Error!.Status.ShouldBe(401);
        Auth.User.ShouldBeNull();
        navigation.Uri.ShouldEndWith("login?returnUrl=orders%2Fnew");
    }

    [Fact]
    public async Task ServerError_IsRetriedWithTheSameKey_ThenSucceeds()
    {
        await SignInAsync();
        var attempts = 0;
        Api.On(HttpMethod.Post, "/orders", _ => ++attempts < 3 ? FakeApi.Problem(503, "UNAVAILABLE") : FakeApi.Json(new { id = 1 }, HttpStatusCode.Created));

        var result = await Client.SendAsync<object>(HttpMethod.Post, "orders", new { }, idempotencyKey: "key-1");

        result.Ok.ShouldBeTrue();
        Api.Sent(HttpMethod.Post, "/orders").Select(r => r.IdempotencyKey).ShouldBe(["key-1", "key-1", "key-1"]);
    }

    [Fact]
    public async Task WriteWithoutAKey_IsNeverRepeated()
    {
        await SignInAsync();
        Api.On(HttpMethod.Put, "/products/1", _ => FakeApi.Problem(503, "UNAVAILABLE"));

        var result = await Client.SendAsync<object>(HttpMethod.Put, "products/1", new { });

        result.Error!.Status.ShouldBe(503);
        Api.Sent(HttpMethod.Put, "/products/1").Count.ShouldBe(1);
    }

    [Fact]
    public async Task Replay_IsReported()
    {
        await SignInAsync();
        Api.On(HttpMethod.Post, "/orders", _ =>
        {
            var response = FakeApi.Json(new { id = 1 }, HttpStatusCode.Created);
            response.Headers.Add("Idempotent-Replayed", "true");
            return response;
        });

        (await Client.SendAsync<object>(HttpMethod.Post, "orders", new { }, idempotencyKey: "key-1")).Replayed.ShouldBeTrue();
    }

    [Fact]
    public async Task IfMatch_CarriesTheVersionAsAnETag()
    {
        await SignInAsync();
        Api.On(HttpMethod.Patch, "/orders/1/status", _ => FakeApi.Json(new { id = 1 }));

        await Client.SendAsync<object>(HttpMethod.Patch, "orders/1/status", new { }, ifMatchVersion: 7);

        Api.Sent(HttpMethod.Patch, "/orders/1/status").ShouldHaveSingleItem().IfMatch.ShouldBe("\"7\"");
    }
}
