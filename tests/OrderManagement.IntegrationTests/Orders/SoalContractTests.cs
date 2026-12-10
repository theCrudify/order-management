using System.Net;
using System.Text;
using System.Text.Json;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.IntegrationTests.Database;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>
/// The requests of the brief, written out as raw text exactly as a reviewer would send them: same paths,
/// same field names, nothing extra in the body. The only addition is the Idempotency-Key header on POST /orders,
/// which the brief itself suggests. If one of these fails, the API no longer matches the brief.
/// </summary>
[Collection(ApiTests.Name)]
public sealed class SoalContractTests(IntegrationApiFactory factory) : ApiTestBase(factory)
{
    private static readonly Guid s_productId = new("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task CreateOrder_WithTheBodyOfTheBrief_Returns201()
    {
        using var client = await CustomerWithProductAsync();

        using var response = await SendAsync(client, HttpMethod.Post, "/orders", CreateOrderBody(), idempotencyKey: Guid.NewGuid().ToString());

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = await ReadJsonAsync(response);
        order.GetProperty("id").GetGuid().ShouldNotBe(Guid.Empty);
        order.GetProperty("customerId").GetGuid().ShouldBe(TestUsers.CustomerA.Id);
        order.GetProperty("status").GetString().ShouldBe("Pending");
        order.GetProperty("shippingAddress").GetString().ShouldBe("Jl. Contoh No. 1, Bandung");
        var item = order.GetProperty("items")[0];
        item.GetProperty("productId").GetGuid().ShouldBe(s_productId);
        item.GetProperty("quantity").GetInt32().ShouldBe(10);
    }

    [Fact]
    public async Task GetOrder_ById_Returns200_AndUnknownIdReturns404()
    {
        using var client = await CustomerWithProductAsync();
        using var created = await SendAsync(client, HttpMethod.Post, "/orders", CreateOrderBody(), idempotencyKey: Guid.NewGuid().ToString());
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        using var found = await SendAsync(client, HttpMethod.Get, $"/orders/{id}");
        using var missing = await SendAsync(client, HttpMethod.Get, $"/orders/{Guid.NewGuid()}");

        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadJsonAsync(found)).GetProperty("id").GetGuid().ShouldBe(id);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListOrders_WithStatusCustomerDateRangeAndPaging_Returns200()
    {
        using var client = await CustomerWithProductAsync();
        using var created = await SendAsync(client, HttpMethod.Post, "/orders", CreateOrderBody(), idempotencyKey: Guid.NewGuid().ToString());
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        using var response = await SendAsync(
            client, HttpMethod.Get, $"/orders?status=Pending&customerId={TestUsers.CustomerA.Id}&fromDate=2020-01-01&toDate=2099-12-31&page=1&pageSize=20");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await ReadJsonAsync(response);
        page.GetProperty("items").EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ShouldBe([id]);
        page.GetProperty("page").GetInt32().ShouldBe(1);
        page.GetProperty("pageSize").GetInt32().ShouldBe(20);
        page.GetProperty("totalItems").GetInt64().ShouldBe(1);
        page.GetProperty("totalPages").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task UpdateStatus_WithOnlyTheStatusField_Returns200()
    {
        using var customer = await CustomerWithProductAsync();
        using var created = await SendAsync(customer, HttpMethod.Post, "/orders", CreateOrderBody(), idempotencyKey: Guid.NewGuid().ToString());
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await SendAsync(admin, HttpMethod.Patch, $"/orders/{id}/status", """{ "status": "Confirmed" }""");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadJsonAsync(response)).GetProperty("status").GetString().ShouldBe("Confirmed");
    }

    [Fact]
    public async Task CancelOrder_WithoutABody_Returns200_AndTheStockComesBack()
    {
        using var customer = await CustomerWithProductAsync();
        using var created = await SendAsync(customer, HttpMethod.Post, "/orders", CreateOrderBody(), idempotencyKey: Guid.NewGuid().ToString());
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();
        (await StockAsync()).ShouldBe(5);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await SendAsync(admin, HttpMethod.Post, $"/orders/{id}/cancel");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadJsonAsync(response)).GetProperty("status").GetString().ShouldBe("Cancelled");
        (await StockAsync()).ShouldBe(15);
    }

    /// <summary>
    /// The transition table of the brief, all 25 combinations: Pending → Confirmed | Cancelled,
    /// Confirmed → Shipped | Cancelled, Shipped → Delivered; Delivered and Cancelled are final.
    /// </summary>
    [Theory]
    [InlineData("Pending", "Pending", false)]
    [InlineData("Pending", "Confirmed", true)]
    [InlineData("Pending", "Shipped", false)]
    [InlineData("Pending", "Delivered", false)]
    [InlineData("Pending", "Cancelled", true)]
    [InlineData("Confirmed", "Pending", false)]
    [InlineData("Confirmed", "Confirmed", false)]
    [InlineData("Confirmed", "Shipped", true)]
    [InlineData("Confirmed", "Delivered", false)]
    [InlineData("Confirmed", "Cancelled", true)]
    [InlineData("Shipped", "Pending", false)]
    [InlineData("Shipped", "Confirmed", false)]
    [InlineData("Shipped", "Shipped", false)]
    [InlineData("Shipped", "Delivered", true)]
    [InlineData("Shipped", "Cancelled", false)]
    [InlineData("Delivered", "Pending", false)]
    [InlineData("Delivered", "Confirmed", false)]
    [InlineData("Delivered", "Shipped", false)]
    [InlineData("Delivered", "Delivered", false)]
    [InlineData("Delivered", "Cancelled", false)]
    [InlineData("Cancelled", "Pending", false)]
    [InlineData("Cancelled", "Confirmed", false)]
    [InlineData("Cancelled", "Shipped", false)]
    [InlineData("Cancelled", "Delivered", false)]
    [InlineData("Cancelled", "Cancelled", false)]
    public async Task UpdateStatus_FollowsTheTransitionTable(string from, string to, bool allowed)
    {
        var id = Guid.NewGuid();
        await Factory.Database.InsertOrderAsync(id, Ct, from, TestUsers.CustomerA.Id);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await SendAsync(admin, HttpMethod.Patch, $"/orders/{id}/status", $$"""{ "status": "{{to}}" }""");

        response.StatusCode.ShouldBe(allowed ? HttpStatusCode.OK : HttpStatusCode.UnprocessableEntity);
        (await Factory.Database.ScalarAsync<string>($"SELECT status FROM oms.orders WHERE id = '{id}'", Ct)).ShouldBe(allowed ? to : from);
    }

    private Task<int> StockAsync() =>
        Factory.Database.ScalarAsync<int>($"SELECT stock_quantity FROM oms.products WHERE id = '{s_productId}'", Ct);

    private static string CreateOrderBody() =>
        $$"""
        {
          "customerId": "{{TestUsers.CustomerA.Id}}",
          "items": [ { "productId": "{{s_productId}}", "quantity": 10 } ],
          "shippingAddress": "Jl. Contoh No. 1, Bandung"
        }
        """;

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string? json = null, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.Clone();
    }

    /// <summary>A signed-in customer and "Product X" with stock 15, as in the brief's scenario.</summary>
    private async Task<HttpClient> CustomerWithProductAsync()
    {
        await Factory.Database.InsertProductAsync(s_productId, stock: 15, Ct, name: "Product X");
        return await Factory.CreateClientAsAsync(TestUsers.CustomerA);
    }
}
