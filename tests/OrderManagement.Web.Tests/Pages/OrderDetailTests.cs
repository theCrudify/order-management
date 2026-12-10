using System.Text.Json;
using Bunit;
using OrderManagement.Contracts.Orders;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Web.Pages.Orders;

namespace OrderManagement.Web.Tests.Pages;

/// <summary>Client problem 3 (two admins, inconsistent status) as seen from the order page.</summary>
public sealed class OrderDetailTests : WebTestBase
{
    private static readonly Guid s_orderId = new("40000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset s_now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string s_path = $"/orders/{s_orderId}";

    public static TheoryData<string, string[]> TransitionsOfTheBrief => new()
    {
        { OrderStatuses.Pending, [OrderStatuses.Confirmed, OrderStatuses.Cancelled] },
        { OrderStatuses.Confirmed, [OrderStatuses.Shipped, OrderStatuses.Cancelled] },
        { OrderStatuses.Shipped, [OrderStatuses.Delivered] },
        { OrderStatuses.Delivered, [] },
        { OrderStatuses.Cancelled, [] },
    };

    [Theory]
    [MemberData(nameof(TransitionsOfTheBrief))]
    public async Task ActionButtons_AreExactlyWhatTheServerAllows(string status, string[] allowed)
    {
        var cut = await RenderAsync(Order(status, 1, allowed));

        cut.FindAll("[data-testid=status-actions] button").Select(b => b.GetAttribute("data-testid")).ShouldBe(allowed.Select(a => $"action-{a}"));
    }

    [Fact]
    public async Task History_IsShownAsATimeline()
    {
        var cut = await RenderAsync(Order(OrderStatuses.Confirmed, 2, OrderStatuses.Shipped));

        var entries = cut.FindAll("[data-testid=status-history] li").Select(e => e.TextContent).ToArray();
        entries.Length.ShouldBe(2);
        entries[1].ShouldContain("Pending → Confirmed");
        entries[1].ShouldContain("Ayu Admin");
    }

    [Fact]
    public async Task Ship_SendsTheVersionOnScreenAsIfMatch_WithAKey()
    {
        var cut = await RenderAsync(Order(OrderStatuses.Confirmed, 3, OrderStatuses.Shipped, OrderStatuses.Cancelled));
        Api.On(HttpMethod.Patch, $"{s_path}/status", _ => FakeApi.Json(Order(OrderStatuses.Shipped, 4, OrderStatuses.Delivered)));

        cut.Find("[data-testid=action-Shipped]").Click();
        cut.Find("[data-testid=confirm-action]").Click();

        cut.WaitForAssertion(() => Api.Sent(HttpMethod.Get, s_path).Count.ShouldBe(2));
        var sent = Api.Sent(HttpMethod.Patch, $"{s_path}/status").ShouldHaveSingleItem();
        sent.IfMatch.ShouldBe("\"3\"");
        sent.IdempotencyKey.ShouldNotBeNullOrWhiteSpace();
        using var body = JsonDocument.Parse(sent.Body!);
        body.RootElement.GetProperty("status").GetString().ShouldBe(OrderStatuses.Shipped);
    }

    [Fact]
    public async Task Cancel_GoesToTheCancelEndpoint_WithTheReason()
    {
        var cut = await RenderAsync(Order(OrderStatuses.Pending, 1, OrderStatuses.Confirmed, OrderStatuses.Cancelled));
        Api.On(HttpMethod.Post, $"{s_path}/cancel", _ => FakeApi.Json(Order(OrderStatuses.Cancelled, 2)));

        cut.Find("[data-testid=action-Cancelled]").Click();
        cut.Find("#reason").Change("Salah pesan");
        cut.Find("[data-testid=confirm-action]").Click();

        cut.WaitForAssertion(() => Api.Sent(HttpMethod.Post, $"{s_path}/cancel").ShouldHaveSingleItem().Body!.ShouldContain("Salah pesan"));
    }

    [Fact]
    public async Task Conflict_ShowsWhoChangedIt_IsNotRetried_AndReloadFetchesTheOrderAgain()
    {
        var cut = await RenderAsync(Order(OrderStatuses.Confirmed, 3, OrderStatuses.Shipped, OrderStatuses.Cancelled));
        Api.On(HttpMethod.Post, $"{s_path}/cancel", _ => FakeApi.Problem(
            409, ErrorCodes.ConcurrencyConflict, meta: new { currentStatus = OrderStatuses.Shipped, currentVersion = 4, lastChangedBy = "Ayu Admin" }));

        cut.Find("[data-testid=action-Cancelled]").Click();
        cut.Find("[data-testid=confirm-action]").Click();

        cut.WaitForAssertion(() => cut.Find("[data-testid=api-error-message]").TextContent.ShouldContain("Ayu Admin"));
        cut.Find("[data-testid=api-error-message]").TextContent.ShouldContain("Shipped");
        Api.Sent(HttpMethod.Post, $"{s_path}/cancel").Count.ShouldBe(1);
        cut.FindAll("[data-testid=confirm-dialog]").ShouldBeEmpty();

        Api.On(HttpMethod.Get, s_path, _ => FakeApi.Json(Order(OrderStatuses.Shipped, 4, OrderStatuses.Delivered)));
        cut.Find("[data-testid=reload-order]").Click();

        cut.WaitForAssertion(() => cut.FindAll("[data-testid=status-actions] button").Select(b => b.GetAttribute("data-testid")).ShouldBe(["action-Delivered"]));
        cut.FindAll("[data-testid=api-error]").ShouldBeEmpty();
    }

    [Fact]
    public async Task OrderOfSomeoneElse_ShowsTheServerError_NotABlankPage()
    {
        await SignInAsync(Permissions.OrdersReadOwn);
        Api.On(HttpMethod.Get, s_path, _ => FakeApi.Problem(404, ErrorCodes.OrderNotFound, "Order was not found."));

        var cut = Render<OrderDetail>(p => p.Add(d => d.Id, s_orderId));

        cut.WaitForAssertion(() => cut.Find("[data-testid=api-error-message]").TextContent.ShouldBe("Order was not found."));
    }

    private static OrderResponse Order(string status, int version, params string[] allowed) => new(
        s_orderId, "ORD-000001", UserId, status, "Jl. Merdeka No. 10, Bandung", [new OrderItemResponse(Guid.Empty, "Beras", 75000, 2, 150000)], 150000, version,
        s_now, s_now, CancelledAt: null, CancelReason: null, allowed);

    private async Task<IRenderedComponent<OrderDetail>> RenderAsync(OrderResponse order)
    {
        await SignInAsync(Permissions.OrdersReadAll);
        Api.On(HttpMethod.Get, s_path, _ => FakeApi.Json(order));
        Api.On(HttpMethod.Get, $"{s_path}/history", _ => FakeApi.Json(new OrderStatusHistoryResponse[]
        {
            new(FromStatus: null, OrderStatuses.Pending, UserId, "Toko Sumber Rejeki", Reason: null, s_now),
            new(OrderStatuses.Pending, OrderStatuses.Confirmed, Guid.Empty, "Ayu Admin", Reason: null, s_now.AddMinutes(5)),
        }));
        var cut = Render<OrderDetail>(p => p.Add(d => d.Id, s_orderId));
        cut.WaitForAssertion(() => cut.FindAll("[data-testid=status-history] li").Count.ShouldBe(2));
        return cut;
    }
}
