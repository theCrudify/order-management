using System.Net;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Contracts.Products;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Web.Pages.Orders;

namespace OrderManagement.Web.Tests.Pages;

/// <summary>Client problem 1 (double orders) and 2 (stock) as seen from the order form.</summary>
public sealed class OrderCreateTests : WebTestBase
{
    private const string Address = "Jl. Merdeka No. 10, Bandung";
    private static readonly Guid s_rice = new("10000000-0000-0000-0000-000000000001");
    private static readonly Guid s_sugar = new("10000000-0000-0000-0000-000000000002");
    private static readonly Guid s_orderId = new("40000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset s_now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ValidForm_SendsExactlyTheBodyOfTheBrief_AndOpensTheNewOrder()
    {
        var cut = await RenderFormAsync();
        Api.On(HttpMethod.Post, "/orders", _ => FakeApi.Json(Order(), HttpStatusCode.Created));
        Fill(cut, s_rice, 2);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith($"orders/{s_orderId}"));
        var sent = Api.Sent(HttpMethod.Post, "/orders").ShouldHaveSingleItem();
        sent.IdempotencyKey.ShouldNotBeNullOrWhiteSpace();
        using var body = JsonDocument.Parse(sent.Body!);
        body.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["customerId", "items", "shippingAddress"]);
        body.RootElement.GetProperty("customerId").GetGuid().ShouldBe(UserId);
        body.RootElement.GetProperty("shippingAddress").GetString().ShouldBe(Address);
        var item = body.RootElement.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        item.EnumerateObject().Select(p => p.Name).ShouldBe(["productId", "quantity"]);
        item.GetProperty("productId").GetGuid().ShouldBe(s_rice);
        item.GetProperty("quantity").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task SubmittingThreeTimesQuickly_SendsOneRequest()
    {
        var cut = await RenderFormAsync();
        var server = new TaskCompletionSource<HttpResponseMessage>();
        Api.On(HttpMethod.Post, "/orders", _ => server.Task);
        Fill(cut, s_rice, 1);

        cut.Find("form").Submit();
        cut.Find("form").Submit();
        cut.Find("form").Submit();

        Api.Sent(HttpMethod.Post, "/orders").Count.ShouldBe(1);
        cut.Find("[data-testid=submit-order]").HasAttribute("disabled").ShouldBeTrue();
        server.SetResult(FakeApi.Json(Order(), HttpStatusCode.Created));
        cut.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith($"orders/{s_orderId}"));
        Api.Sent(HttpMethod.Post, "/orders").Count.ShouldBe(1);
    }

    [Fact]
    public async Task EmptyForm_ShowsTheSharedValidationMessages_WithoutCallingTheServer()
    {
        var cut = await RenderFormAsync();
        cut.Find("[data-testid=shipping-address]").Change("   ");

        cut.Find("form").Submit();

        cut.FindAll(".field-error").Select(e => e.TextContent).ShouldContain(text => text.Contains("Shipping", StringComparison.OrdinalIgnoreCase));
        Api.Sent(HttpMethod.Post, "/orders").ShouldBeEmpty();
    }

    [Fact]
    public async Task InsufficientStock_IsShownOnTheRowOfThatProduct_AndStockIsReloaded()
    {
        var cut = await RenderFormAsync();
        Api.On(HttpMethod.Post, "/orders", _ => FakeApi.Problem(422, ErrorCodes.InsufficientStock, meta: new { productId = s_sugar, requested = 9, available = 3 }));
        Fill(cut, s_rice, 1);
        cut.FindAll("button").First(b => b.TextContent.Contains("Tambah barang", StringComparison.Ordinal)).Click();
        cut.Find("[data-testid=item-product-1]").Change(s_sugar.ToString());
        cut.Find("[data-testid=item-quantity-1]").Change("9");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => cut.Find("[data-testid=alert-reference]").TextContent.ShouldBe("corr-123"));
        var rows = cut.FindAll("form > .row");
        rows[0].QuerySelector(".field-error").ShouldBeNull();
        rows[1].QuerySelector(".field-error")!.TextContent.ShouldContain("Tersedia: 3");
        Api.Sent(HttpMethod.Get, "/products").Count.ShouldBe(2);
    }

    [Fact]
    public async Task ServerValidationErrors_AreShownOnTheirFields()
    {
        var cut = await RenderFormAsync();
        Api.On(HttpMethod.Post, "/orders", _ => FakeApi.Problem(
            400, ErrorCodes.ValidationFailed, errors: new Dictionary<string, string[]>(StringComparer.Ordinal) { ["shippingAddress"] = ["Alamat ditolak server."] }));
        Fill(cut, s_rice, 1);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => cut.Find(".field-invalid .field-error").TextContent.ShouldBe("Alamat ditolak server."));
    }

    [Fact]
    public async Task RetryAfterTheServerCouldNotBeReached_ReusesTheKey_ButARefusedAttemptGetsANewOne()
    {
        var cut = await RenderFormAsync();
        var outcome = "down";
        Api.On(HttpMethod.Post, "/orders", _ => outcome switch
        {
            "down" => FakeApi.Problem(503, "UNAVAILABLE"),
            "refused" => FakeApi.Problem(422, ErrorCodes.InsufficientStock, meta: new { productId = s_rice, available = 0 }),
            _ => FakeApi.Json(Order(), HttpStatusCode.Created),
        });
        Fill(cut, s_rice, 1);

        cut.Find("form").Submit();
        cut.WaitForAssertion(() => cut.Find("[data-testid=api-error]").ShouldNotBeNull(), TimeSpan.FromSeconds(5));
        outcome = "refused";
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Api.Sent(HttpMethod.Post, "/orders").Count.ShouldBe(4));
        cut.WaitForAssertion(() => cut.Find("[data-testid=api-error]").TextContent.ShouldContain("Stok"));
        outcome = "ok";
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Api.Sent(HttpMethod.Post, "/orders").Count.ShouldBe(5));

        var keys = Api.Sent(HttpMethod.Post, "/orders").Select(r => r.IdempotencyKey).ToArray();
        keys.Take(4).Distinct(StringComparer.Ordinal).ShouldHaveSingleItem("the automatic retries and the manual retry are the same attempt");
        keys[4].ShouldNotBe(keys[0], "a corrected form after a refusal is a new attempt");
    }

    [Fact]
    public async Task ReplayedAnswer_StillOpensTheOrder_AndSaysSo()
    {
        var cut = await RenderFormAsync();
        Api.On(HttpMethod.Post, "/orders", _ =>
        {
            var response = FakeApi.Json(Order(), HttpStatusCode.Created);
            response.Headers.Add("Idempotent-Replayed", "true");
            return response;
        });
        Fill(cut, s_rice, 1);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith($"orders/{s_orderId}?replayed=true"));
    }

    [Fact]
    public async Task WithoutPermission_TheFormIsNotOffered()
    {
        await SignInAsync(Permissions.OrdersReadOwn);

        Render<OrderCreate>().Find("[data-testid=no-access]").TextContent.ShouldContain(Permissions.OrdersCreate);
    }

    private static OrderResponse Order() => new(
        s_orderId, "ORD-000001", UserId, OrderStatuses.Pending, Address, [new OrderItemResponse(s_rice, "Beras", 75000, 2, 150000)], 150000, 1, s_now, s_now,
        CancelledAt: null, CancelReason: null, [OrderStatuses.Cancelled]);

    private static void Fill(IRenderedComponent<OrderCreate> cut, Guid productId, int quantity)
    {
        cut.Find("[data-testid=item-product-0]").Change(productId.ToString());
        cut.Find("[data-testid=item-quantity-0]").Change(quantity.ToString(System.Globalization.CultureInfo.InvariantCulture));
        cut.Find("[data-testid=shipping-address]").Change(Address);
    }

    private async Task<IRenderedComponent<OrderCreate>> RenderFormAsync()
    {
        await SignInAsync(Permissions.OrdersCreate, Permissions.ProductsRead);
        Api.On(HttpMethod.Get, "/products", _ => FakeApi.Json(new PagedResponse<ProductResponse>(
            [new ProductResponse(s_rice, "Beras", 15, 75000, 1, s_now, s_now), new ProductResponse(s_sugar, "Gula", 3, 17500, 1, s_now, s_now)], 1, 100, 2, 1)));
        var cut = Render<OrderCreate>();
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=item-product-0] option").Count.ShouldBe(3));
        return cut;
    }
}
