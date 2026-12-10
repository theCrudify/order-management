using System.Net;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Products;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Products;

[Collection(ApiTests.Name)]
public sealed class ProductEndpointsTests(IntegrationApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Create_Get_Update_Restock()
    {
        using var client = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);

        using var createResponse = await client.PostApiAsync("/products", new CreateProductRequest("  Kopi Robusta 1kg ", 15, 95000.50m));
        var created = await createResponse.ReadAsync<ProductResponse>(HttpStatusCode.Created);
        created.ShouldSatisfyAllConditions(
            () => created.Name.ShouldBe("Kopi Robusta 1kg"),
            () => created.StockQuantity.ShouldBe(15),
            () => created.Price.ShouldBe(95000.50m),
            () => created.Version.ShouldBe(1));
        createResponse.Headers.Location!.ToString().ShouldBe($"/products/{created.Id}");
        createResponse.Headers.ETag!.Tag.ShouldBe("\"1\"");

        using var getResponse = await client.GetApiAsync($"/products/{created.Id}");
        (await getResponse.ReadAsync<ProductResponse>()).ShouldBe(created);
        getResponse.Headers.CacheControl!.NoStore.ShouldBeTrue();

        using var updateResponse = await client.PutApiAsync($"/products/{created.Id}", new UpdateProductRequest("Kopi Robusta 500g", 52000m));
        var updated = await updateResponse.ReadAsync<ProductResponse>();
        updated.Name.ShouldBe("Kopi Robusta 500g");
        updated.Price.ShouldBe(52000m);
        updated.StockQuantity.ShouldBe(15);
        updateResponse.Headers.ETag!.Tag.ShouldBe("\"2\"");

        using var restockResponse = await client.PostApiAsync($"/products/{created.Id}/restock", new RestockProductRequest(35));
        var restocked = await restockResponse.ReadAsync<ProductResponse>();
        restocked.StockQuantity.ShouldBe(50);
        restocked.Version.ShouldBe(3);
        AllLoggedText().ShouldContain("ProductRestocked");
    }

    [Fact]
    public async Task List_FiltersByNameLiterally_AndPagesInNameOrder()
    {
        using var client = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        foreach (var name in new[] { "Teh Hijau", "Gula 100% Tebu", "Gula Aren", "Beras", "teh hitam" })
        {
            await client.PostApiAsync("/products", new CreateProductRequest(name, 1, 1000m)).ShouldBeAsync(HttpStatusCode.Created);
        }

        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        (await ListAsync(customer, "?name=TEH")).Items.Select(p => p.Name).ShouldBe(["Teh Hijau", "teh hitam"]);
        (await ListAsync(customer, "?name=100%25")).Items.ShouldHaveSingleItem().Name.ShouldBe("Gula 100% Tebu");
        (await ListAsync(customer, "?name=_")).TotalItems.ShouldBe(0);

        var secondPage = await ListAsync(customer, "?page=2&pageSize=2");
        secondPage.Items.Select(p => p.Name).ShouldBe(["Gula Aren", "Teh Hijau"]);
        secondPage.TotalItems.ShouldBe(5);
        secondPage.TotalPages.ShouldBe(3);
        (await ListAsync(customer, string.Empty)).PageSize.ShouldBe(20);
    }

    [Fact]
    public async Task InvalidUnknownAndDuplicate_UseTheSharedErrorFormat()
    {
        using var client = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        using var createResponse = await client.PostApiAsync("/products", new CreateProductRequest("Sabun", 1, 1000m));
        var sabun = await createResponse.ReadAsync<ProductResponse>(HttpStatusCode.Created);
        await client.PostApiAsync("/products", new CreateProductRequest("Sampo", 1, 1000m)).ShouldBeAsync(HttpStatusCode.Created);

        var invalid = await client.PostApiAsync("/products", new CreateProductRequest(" ", -1, 10.123m))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        invalid.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order().ShouldBe(["name", "price", "stockQuantity"]);
        await client.PostApiAsync($"/products/{sabun.Id}/restock", new RestockProductRequest(0)).ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await client.GetApiAsync("/products?pageSize=101").ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var unknown = Guid.NewGuid();
        await client.GetApiAsync($"/products/{unknown}").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.ProductNotFound);
        await client.PutApiAsync($"/products/{unknown}", new UpdateProductRequest("Nothing", 1m)).ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.ProductNotFound);
        await client.PostApiAsync($"/products/{unknown}/restock", new RestockProductRequest(1)).ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.ProductNotFound);

        await client.PostApiAsync("/products", new CreateProductRequest("Sabun", 1, 1000m)).ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.DuplicateResource);
        await client.PutApiAsync($"/products/{sabun.Id}", new UpdateProductRequest("Sampo", 1000m)).ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.DuplicateResource);
        await client.PutApiAsync($"/products/{sabun.Id}", new UpdateProductRequest("Sabun", 1200m)).ShouldBeAsync(HttpStatusCode.OK);
    }

    private static async Task<PagedResponse<ProductResponse>> ListAsync(HttpClient client, string query)
    {
        using var response = await client.GetApiAsync("/products" + query);
        return await response.ReadAsync<PagedResponse<ProductResponse>>();
    }
}
