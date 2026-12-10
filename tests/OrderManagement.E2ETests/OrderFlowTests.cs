using OrderManagement.Contracts.Orders;
using OrderManagement.Testing;
using Shouldly;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace OrderManagement.E2ETests;

/// <summary>The functional requirements of the brief, walked through as a user would.</summary>
[Collection(BrowserTests.Name)]
public sealed class OrderFlowTests(E2EApp app) : E2ETestBase(app)
{
    [Fact]
    public async Task Session_SurvivesAReload_WithoutAnythingInBrowserStorage_AndEndsOnLogout()
    {
        var anonymous = await NewAnonymousPageAsync();
        await anonymous.GotoAsync("/");
        await anonymous.WaitForURLAsync("**/app/login");

        var page = await SignInAsync(TestUsers.CustomerA);
        await Expect(page.Locator("[data-testid=current-user]")).ToContainTextAsync(TestUsers.CustomerA.FullName);
        (await page.Locator(".topbar nav a").AllInnerTextsAsync()).ShouldBe(["Order", "Produk", "Akun"]);

        await page.ReloadAsync();
        await Expect(page.Locator("[data-testid=current-user]")).ToContainTextAsync(TestUsers.CustomerA.FullName);
        (await page.EvaluateAsync<int>("() => localStorage.length + sessionStorage.length")).ShouldBe(0);
        (await page.EvaluateAsync<string>("() => document.cookie")).ShouldBeEmpty("the refresh cookie must not be readable by script");

        await page.ClickAsync("[data-testid=logout]");
        await page.WaitForURLAsync("**/app/login**");
        await page.GotoAsync("/app/orders");
        await page.WaitForURLAsync("**/app/login**");
    }

    [Fact]
    public async Task Lifecycle_ConfirmShipDeliver_ButtonsFollowTheStatus_AndHistoryGrows()
    {
        var product = await SeedProductAsync(10, "Beras 5kg");
        var order = await CreateOrderAsync(TestUsers.CustomerA, product, 1);
        var page = await SignInAsync(TestUsers.Admin1);
        await OpenOrderAsync(page, order.Id);
        (await Actions(page).AllInnerTextsAsync()).ShouldBe(["Konfirmasi", "Batalkan"]);

        await ActAsync(page, OrderStatuses.Confirmed);
        await Expect(Actions(page)).ToHaveTextAsync(["Kirim", "Batalkan"]);
        await ActAsync(page, OrderStatuses.Shipped);
        await Expect(Actions(page)).ToHaveTextAsync(["Tandai diterima"]);
        await ActAsync(page, OrderStatuses.Delivered);

        await Expect(page.Locator("h1")).ToContainTextAsync(OrderStatuses.Delivered);
        await Expect(Actions(page)).ToHaveCountAsync(0);
        await Expect(page.Locator("[data-testid=status-history] li")).ToHaveCountAsync(4);
    }

    [Fact]
    public async Task Cancel_ByTheCustomer_GivesTheStockBack()
    {
        var product = await SeedProductAsync(10, "Beras 5kg");
        var page = await SignInAsync(TestUsers.CustomerA);
        await FillOrderFormAsync(page, product, 4);
        await page.ClickAsync("[data-testid=submit-order]");
        await page.Locator("[data-testid=status-history] li").First.WaitForAsync();
        (await StockAsync(product)).ShouldBe(6);
        (await Actions(page).AllInnerTextsAsync()).ShouldBe(["Batalkan"], "a customer may cancel, not confirm");

        await ActAsync(page, OrderStatuses.Cancelled);

        await Expect(page.Locator("h1")).ToContainTextAsync(OrderStatuses.Cancelled);
        (await StockAsync(product)).ShouldBe(10);
        await page.GotoAsync("/app/products");
        await Expect(page.Locator($"[data-testid='stock-{product}']")).ToHaveTextAsync("10");
    }

    [Fact]
    public async Task List_FilterLivesInTheAddress_AndSurvivesAReload()
    {
        var product = await SeedProductAsync(50, "Beras 5kg");
        await CreateOrderAsync(TestUsers.CustomerA, product, 1);
        await CreateOrderAsync(TestUsers.CustomerB, product, 1, OrderStatuses.Confirmed);
        var page = await SignInAsync(TestUsers.Admin1);
        await Expect(page.Locator("[data-testid=orders-table] tbody tr")).ToHaveCountAsync(2);

        await page.SelectOptionAsync("#f-status", OrderStatuses.Confirmed);
        await page.ClickAsync("[data-testid=apply-filters]");

        await page.WaitForURLAsync("**/app/orders?status=Confirmed");
        await Expect(page.Locator("[data-testid=orders-table] tbody tr")).ToHaveCountAsync(1);
        await page.ReloadAsync();
        await Expect(page.Locator("[data-testid=orders-table] tbody tr")).ToHaveCountAsync(1);
        await Expect(page.Locator("[data-testid=orders-table] tbody tr")).ToContainTextAsync(TestUsers.CustomerB.Id.ToString());
    }

    [Fact]
    public async Task WhatAUserSees_FollowsTheirPermissions()
    {
        var product = await SeedProductAsync(10, "Beras 5kg");
        var order = await CreateOrderAsync(TestUsers.CustomerA, product, 1, OrderStatuses.Confirmed);

        var customer = await SignInAsync(TestUsers.CustomerA);
        await customer.GotoAsync("/app/admin/users");
        await Expect(customer.Locator("[data-testid=no-access]")).ToBeVisibleAsync();

        var warehouse = await SignInAsync(TestUsers.Warehouse1);
        (await warehouse.Locator(".topbar nav a").AllInnerTextsAsync()).ShouldBe(["Order", "Produk", "Akun"]);
        await OpenOrderAsync(warehouse, order.Id);
        (await Actions(warehouse).AllInnerTextsAsync()).ShouldBe(["Kirim"], "a warehouse user ships; cancelling is not theirs");

        var superAdmin = await SignInAsync(TestUsers.SuperAdmin);
        (await superAdmin.Locator(".topbar nav a").AllInnerTextsAsync()).ShouldBe(["Order", "Produk", "Pengguna", "Peran", "Akun"]);
    }
}
