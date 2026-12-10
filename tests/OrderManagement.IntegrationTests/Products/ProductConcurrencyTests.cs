using System.Net;
using OrderManagement.Contracts.Products;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.IntegrationTests.Database;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Products;

[Collection(ApiTests.Name)]
[Trait("Category", "Concurrency")]
public sealed class ProductConcurrencyTests(IntegrationApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task TwentyConcurrentRestocks_AllCount()
    {
        var productId = Guid.NewGuid();
        await Factory.Database.InsertProductAsync(productId, stock: 7, Ct);
        using var client = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);

        var statuses = await ConcurrentRunner.RunAsync(20, async _ =>
        {
            using var response = await client.PostApiAsync($"/products/{productId}/restock", new RestockProductRequest(5));
            return response.StatusCode;
        });

        statuses.ShouldAllBe(s => s == HttpStatusCode.OK);
        (await Factory.Database.ScalarAsync<int>($"SELECT stock_quantity FROM oms.products WHERE id = '{productId}'", Ct)).ShouldBe(107);
    }

    [Fact]
    public async Task SameNameCreatedTwiceAtOnce_CreatesOneProduct()
    {
        using var client = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);

        var statuses = await ConcurrentRunner.RunAsync(2, async _ =>
        {
            using var response = await client.PostApiAsync("/products", new CreateProductRequest("Hot Item", 1, 1000m));
            return response.StatusCode;
        });

        statuses.Order().ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);
        (await Factory.Database.ScalarAsync<long>("SELECT count(*) FROM oms.products WHERE name = 'Hot Item'", Ct)).ShouldBe(1);
    }
}
