using System.Net;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

/// <summary>Ownership rules of the access matrix: what "own" and "any" mean for orders.</summary>
[Collection(ApiTests.Name)]
public sealed class OrderAccessTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    [Fact]
    public async Task Customer_OrdersOnlyForThemselves()
    {
        var product = await SeedProductAsync(stock: 10);
        using var customer = await Factory.CreateClientAsAsync(TestUsers.CustomerA);

        await CreateOrderAsync(customer, TestUsers.CustomerA, (product, 1));
        var problem = await customer.PostApiAsync("/orders", OrderFor(TestUsers.CustomerB, (product, 1)))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        problem.GetProperty("meta").GetProperty("requiredPermission").GetString().ShouldBe(Permissions.OrdersCreateAny);
        (await StockAsync(product)).ShouldBe(9);
    }

    [Fact]
    public async Task Admin_OrdersOnBehalfOfAnyActiveCustomer_AndIsRecordedAsTheActor()
    {
        var product = await SeedProductAsync(stock: 10);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);

        var order = await CreateOrderAsync(admin, TestUsers.CustomerB, (product, 2));
        order.CustomerId.ShouldBe(TestUsers.CustomerB.Id);
        using var history = await admin.GetApiAsync($"/orders/{order.Id}/history");
        (await history.ReadAsync<List<OrderStatusHistoryResponse>>()).Single().ChangedBy.ShouldBe(TestUsers.Admin1.FullName);

        foreach (var notACustomer in new[] { TestUsers.Warehouse1.Id, TestUsers.Admin1.Id, Guid.NewGuid() })
        {
            await admin.PostApiAsync("/orders", new CreateOrderRequest(notACustomer, [new(product, 1)], Address))
                .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.UnknownCustomer);
        }

        (await StockAsync(product)).ShouldBe(8);
    }

    [Fact]
    public async Task SomeoneElsesOrder_LooksLikeItDoesNotExist()
    {
        var product = await SeedProductAsync(stock: 10);
        using var owner = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var stranger = await Factory.CreateClientAsAsync(TestUsers.CustomerB);
        using var warehouse = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        var order = await CreateOrderAsync(owner, TestUsers.CustomerA, (product, 1));

        await stranger.GetApiAsync($"/orders/{order.Id}").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.OrderNotFound);
        await stranger.GetApiAsync($"/orders/{order.Id}/history").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.OrderNotFound);
        await owner.GetApiAsync($"/orders/{order.Id}").ShouldBeAsync(HttpStatusCode.OK);
        await warehouse.GetApiAsync($"/orders/{order.Id}").ShouldBeAsync(HttpStatusCode.OK);
        await warehouse.PostApiAsync("/orders", OrderFor(TestUsers.CustomerA, (product, 1))).ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task CustomerList_IsAlwaysLimitedToTheirOwnOrders()
    {
        var product = await SeedProductAsync(stock: 10);
        using var a = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var b = await Factory.CreateClientAsAsync(TestUsers.CustomerB);
        using var admin = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        var orderA = await CreateOrderAsync(a, TestUsers.CustomerA, (product, 1));
        var orderB = await CreateOrderAsync(b, TestUsers.CustomerB, (product, 1));

        (await IdsAsync(a, string.Empty)).ShouldBe([orderA.Id]);
        (await IdsAsync(a, $"?customerId={TestUsers.CustomerA.Id}")).ShouldBe([orderA.Id]);
        (await IdsAsync(admin, string.Empty)).ShouldBe([orderB.Id, orderA.Id]);
        await a.GetApiAsync($"/orders?customerId={TestUsers.CustomerB.Id}").ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }

    private static async Task<List<Guid>> IdsAsync(HttpClient client, string query)
    {
        using var response = await client.GetApiAsync("/orders" + query);
        return [.. (await response.ReadAsync<PagedResponse<OrderListItemResponse>>()).Items.Select(o => o.Id)];
    }
}
