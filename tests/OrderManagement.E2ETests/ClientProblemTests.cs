using Microsoft.Playwright;
using OrderManagement.Contracts.Orders;
using OrderManagement.Testing;
using Shouldly;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace OrderManagement.E2ETests;

/// <summary>The four problems the client reported in the brief, reproduced in a real browser against the real application.</summary>
[Collection(BrowserTests.Name)]
public sealed class ClientProblemTests(E2EApp app) : E2ETestBase(app)
{
    [Fact]
    public async Task Problem1_ClickingSubmitFiveTimes_CreatesOneOrder()
    {
        var product = await SeedProductAsync(50, "Beras 5kg");
        var page = await SignInAsync(TestUsers.CustomerA);
        await FillOrderFormAsync(page, product, 2);

        var submit = page.Locator("[data-testid=submit-order]");
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => submit.ClickAsync(new LocatorClickOptions { Force = true })));

        await page.WaitForURLAsync("**/app/orders/*-*-*-*-*");
        await Expect(page.Locator("h1")).ToContainTextAsync(OrderStatuses.Pending);
        (await OrderCountAsync()).ShouldBe(1);
        (await StockAsync(product)).ShouldBe(48);
    }

    [Fact]
    public async Task Problem2_ScenarioA_TwoCustomersOrderTenOfFifteen_OneSucceeds_StockEndsAtFive()
    {
        var product = await SeedProductAsync(15, "Minyak Goreng 2L");
        var first = await SignInAsync(TestUsers.CustomerA);
        var second = await SignInAsync(TestUsers.CustomerB);
        await FillOrderFormAsync(first, product, 10);
        await FillOrderFormAsync(second, product, 10);

        await Task.WhenAll(first.ClickAsync("[data-testid=submit-order]"), second.ClickAsync("[data-testid=submit-order]"));

        var outcome = first.Locator("[data-testid=status-history], [data-testid=api-error]").First;
        await outcome.WaitForAsync();
        await second.Locator("[data-testid=status-history], [data-testid=api-error]").First.WaitForAsync();
        var refused = await first.Locator("[data-testid=api-error]").CountAsync() == 1 ? first : second;
        var accepted = ReferenceEquals(refused, first) ? second : first;
        await Expect(accepted.Locator("h1")).ToContainTextAsync(OrderStatuses.Pending);
        await Expect(refused.Locator("[data-testid=api-error]")).ToContainTextAsync("Stok tidak cukup");
        await Expect(refused.Locator(".field-error")).ToContainTextAsync("Tersedia: 5");
        (await OrderCountAsync()).ShouldBe(1);
        (await StockAsync(product)).ShouldBe(5);
    }

    [Fact]
    public async Task Problem3_ScenarioB_TwoAdminsOnOneOrder_TheSecondSeesAConflictNamingTheFirst()
    {
        var product = await SeedProductAsync(20, "Gula Pasir 1kg");
        var order = await CreateOrderAsync(TestUsers.CustomerA, product, 4, OrderStatuses.Confirmed);
        var adminA = await SignInAsync(TestUsers.Admin1);
        var adminB = await SignInAsync(TestUsers.Admin2);
        await OpenOrderAsync(adminA, order.Id);
        await OpenOrderAsync(adminB, order.Id);

        await ActAsync(adminA, OrderStatuses.Shipped);
        await Expect(adminA.Locator("h1")).ToContainTextAsync(OrderStatuses.Shipped);
        await ActAsync(adminB, OrderStatuses.Cancelled);

        var conflict = adminB.Locator("[data-testid=api-error-message]");
        await Expect(conflict).ToContainTextAsync(TestUsers.Admin1.FullName);
        await Expect(conflict).ToContainTextAsync(OrderStatuses.Shipped);
        (await StockAsync(product)).ShouldBe(16, "the refused cancel must not give the stock back");

        await adminB.ClickAsync("[data-testid=reload-order]");
        await Expect(adminB.Locator("h1")).ToContainTextAsync(OrderStatuses.Shipped);
        await Expect(adminB.Locator("[data-testid=action-Cancelled]")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Problem4_AnErrorOnScreen_ShowsTheCorrelationIdOfItsResponse()
    {
        var product = await SeedProductAsync(3, "Beras 5kg");
        var page = await SignInAsync(TestUsers.CustomerA);
        await FillOrderFormAsync(page, product, 9);

        var response = await page.RunAndWaitForResponseAsync(
            () => page.ClickAsync("[data-testid=submit-order]"),
            r => r.Request.Method == "POST" && r.Url.EndsWith("/orders", StringComparison.Ordinal));

        response.Status.ShouldBe(422);
        var correlationId = await response.HeaderValueAsync("X-Correlation-ID");
        correlationId.ShouldNotBeNullOrWhiteSpace();
        await Expect(page.Locator("[data-testid=alert-reference]")).ToHaveTextAsync(correlationId);
        (await OrderCountAsync()).ShouldBe(0);
        (await StockAsync(product)).ShouldBe(3);
    }
}
