using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OrderManagement.Contracts.Auth;
using OrderManagement.Contracts.Orders;
using OrderManagement.Contracts.Products;
using Shouldly;
using Xunit;

namespace OrderManagement.SmokeTests;

/// <summary>
/// A short walk through a running deployment, over plain HTTP. Skipped unless SMOKE_BASE_URL is set:
/// <c>SMOKE_BASE_URL=https://example.onrender.com SMOKE_PASSWORD=... dotnet test --project tests/OrderManagement.SmokeTests</c>.
/// It signs in as the demo accounts and leaves one product named SMOKE-… and one cancelled order behind.
/// </summary>
[Trait("Category", "Smoke")]
public sealed class DeployedAppTests : IDisposable
{
    private static readonly string? s_baseUrl = Environment.GetEnvironmentVariable("SMOKE_BASE_URL");
    private static readonly string? s_password = Environment.GetEnvironmentVariable("SMOKE_PASSWORD");

    // A free instance that was asleep needs about a minute to answer its first request.
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(120) };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _client.Dispose();

    [Fact]
    public async Task HealthUiAndErrors_AnswerAsExpected()
    {
        Assert.SkipWhen(s_baseUrl is null, "SMOKE_BASE_URL is not set.");
        _client.BaseAddress = new Uri(s_baseUrl!);

        (await _client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var ready = await _client.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);
        ready.StatusCode.ShouldBe(HttpStatusCode.OK);
        ready.Headers.Contains("X-Correlation-ID").ShouldBeTrue();

        using var ui = await _client.GetAsync(new Uri("/app/", UriKind.Relative), Ct);
        ui.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");

        using var anonymous = await _client.GetAsync(new Uri("/orders", UriKind.Relative), Ct);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        anonymous.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task OrderFlow_DeductsStockOnce_RefusesOverselling_AndCancelGivesItBack()
    {
        Assert.SkipWhen(s_baseUrl is null || s_password is null, "SMOKE_BASE_URL and SMOKE_PASSWORD are not set.");
        _client.BaseAddress = new Uri(s_baseUrl!);
        var warehouse = await SignInAsync("warehouse1@demo.local");
        var admin = await SignInAsync("admin1@demo.local");
        var customer = await SignInAsync("customer1@demo.local");

        using var forbidden = await SendAsync(HttpMethod.Post, "/products", customer.AccessToken, new CreateProductRequest("x", 1, 1));
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var created = await SendAsync(HttpMethod.Post, "/products", warehouse.AccessToken, new CreateProductRequest($"SMOKE-{Guid.NewGuid():N}", 15, 1000));
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var product = (await created.Content.ReadFromJsonAsync<ProductResponse>(Ct))!;
        var body = new CreateOrderRequest(customer.User.Id, [new CreateOrderItemRequest(product.Id, 10)], "Jl. Smoke Test No. 1, Bandung");

        var key = Guid.NewGuid().ToString();
        using var first = await SendAsync(HttpMethod.Post, "/orders", customer.AccessToken, body, key);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = (await first.Content.ReadFromJsonAsync<OrderResponse>(Ct))!;

        using var retry = await SendAsync(HttpMethod.Post, "/orders", customer.AccessToken, body, key);
        retry.Headers.Contains("Idempotent-Replayed").ShouldBeTrue();
        (await retry.Content.ReadFromJsonAsync<OrderResponse>(Ct))!.Id.ShouldBe(order.Id);
        (await StockAsync(product.Id, warehouse.AccessToken)).ShouldBe(5);

        using var second = await SendAsync(HttpMethod.Post, "/orders", customer.AccessToken, body, Guid.NewGuid().ToString());
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await second.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("INSUFFICIENT_STOCK");
        (await StockAsync(product.Id, warehouse.AccessToken)).ShouldBe(5);

        using var confirmed = await SendAsync(HttpMethod.Patch, $"/orders/{order.Id}/status", admin.AccessToken, new UpdateOrderStatusRequest(OrderStatuses.Confirmed));
        confirmed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var cancelled = await SendAsync(HttpMethod.Post, $"/orders/{order.Id}/cancel", customer.AccessToken, body: null);
        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StockAsync(product.Id, warehouse.AccessToken)).ShouldBe(15);
    }

    private async Task<AuthResponse> SignInAsync(string email)
    {
        using var response = await _client.PostAsJsonAsync("/auth/login", new LoginRequest(email, s_password!), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"signing in as {email}");
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(Ct))!;
    }

    private async Task<int> StockAsync(Guid productId, string token)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/products/{productId}", token, body: null);
        return (await response.Content.ReadFromJsonAsync<ProductResponse>(Ct))!.StockQuantity;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string token, object? body, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString());
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request, Ct);
    }
}
