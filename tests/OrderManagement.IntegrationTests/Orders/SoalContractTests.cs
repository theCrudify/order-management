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
/// same field names, nothing extra in the body. If one of these fails, the API no longer matches the brief.
/// </summary>
[Collection(ApiTests.Name)]
public sealed class SoalContractTests(IntegrationApiFactory factory) : ApiTestBase(factory)
{
    private static readonly Guid s_productId = new("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task CreateOrder_WithTheBodyOfTheBrief_Returns201()
    {
        using var client = await CustomerWithProductAsync();

        using var response = await SendAsync(client, HttpMethod.Post, "/orders", CreateOrderBody());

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
        using var created = await SendAsync(client, HttpMethod.Post, "/orders", CreateOrderBody());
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
        using var created = await SendAsync(client, HttpMethod.Post, "/orders", CreateOrderBody());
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

    private static string CreateOrderBody() =>
        $$"""
        {
          "customerId": "{{TestUsers.CustomerA.Id}}",
          "items": [ { "productId": "{{s_productId}}", "quantity": 10 } ],
          "shippingAddress": "Jl. Contoh No. 1, Bandung"
        }
        """;

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string? json = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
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
