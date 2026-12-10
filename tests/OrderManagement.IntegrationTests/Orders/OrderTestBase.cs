using System.Net;
using OrderManagement.Contracts.Orders;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.IntegrationTests.Database;
using OrderManagement.Testing;
using Shouldly;

namespace OrderManagement.IntegrationTests.Orders;

public abstract class OrderTestBase(IntegrationApiFactory factory) : ApiTestBase(factory)
{
    protected const string Address = "Jl. Contoh No. 1, Bandung";

    /// <summary>Test products all cost 1000, which keeps expected totals easy to read.</summary>
    protected const decimal UnitPrice = 1000m;

    protected static CreateOrderRequest OrderFor(TestUser customer, params (Guid ProductId, int Quantity)[] items) =>
        new(customer.Id, [.. items.Select(i => new CreateOrderItemRequest(i.ProductId, i.Quantity))], Address);

    protected static async Task<OrderResponse> CreateOrderAsync(HttpClient client, TestUser customer, params (Guid ProductId, int Quantity)[] items)
    {
        using var response = await client.PostApiAsync("/orders", OrderFor(customer, items));
        return await response.ReadAsync<OrderResponse>(HttpStatusCode.Created);
    }

    protected async Task<Guid> SeedProductAsync(int stock, string? name = null)
    {
        var id = Guid.NewGuid();
        await Factory.Database.InsertProductAsync(id, stock, Ct, name);
        return id;
    }

    protected Task<int> StockAsync(Guid productId) =>
        Factory.Database.ScalarAsync<int>($"SELECT stock_quantity FROM oms.products WHERE id = '{productId}'", Ct);

    protected Task<long> CountAsync(string fromAndWhere) => Factory.Database.ScalarAsync<long>($"SELECT count(*) FROM {fromAndWhere}", Ct);

    protected async Task AssertStockNeverNegativeAsync() => (await CountAsync("oms.products WHERE stock_quantity < 0")).ShouldBe(0);
}
