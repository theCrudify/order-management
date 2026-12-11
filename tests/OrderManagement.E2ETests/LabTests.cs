using Microsoft.Playwright;
using OrderManagement.Testing;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace OrderManagement.E2ETests;

/// <summary>The lab page: every case of the brief from one page, as several users at once.</summary>
[Collection(BrowserTests.Name)]
public sealed class LabTests(E2EApp app) : E2ETestBase(app)
{
    [Fact]
    public async Task Lab_SignsTheAccountsIn_ChecksTheNumbers_RunsEveryCase_AndAllOfThemMatch()
    {
        TestUser[] users = [TestUsers.CustomerA, TestUsers.CustomerB, TestUsers.Admin1, TestUsers.Admin2, TestUsers.Warehouse1];
        var page = await NewAnonymousPageAsync();

        // The password travels after "#", which the lab reads into its password field.
        await page.GotoAsync($"/app/lab#{TestUsers.Password}");
        await page.FillAsync("[data-testid=lab-emails]", string.Join('\n', users.Select(u => u.Email)));
        await page.Locator("[data-testid=lab-emails]").BlurAsync();
        await page.ClickAsync("[data-testid=lab-login]");
        await Expect(page.Locator("[data-testid=lab-accounts] .badge-success")).ToHaveCountAsync(users.Length);

        // More units per order than the product will have: the lab says so and runs nothing.
        await page.FillAsync("[data-testid=lab-quantity]", "20");
        await page.Locator("[data-testid=lab-quantity]").BlurAsync();
        await Expect(page.Locator("[data-testid=lab-errors]")).ToContainTextAsync("melebihi stok awal");
        await Expect(page.Locator("[data-testid=lab-run-all]")).ToBeDisabledAsync();
        await page.FillAsync("[data-testid=lab-quantity]", "10");
        await page.Locator("[data-testid=lab-quantity]").BlurAsync();

        await page.ClickAsync("[data-testid=lab-run-all]");

        await Expect(page.Locator("[data-testid=lab-summary]")).ToHaveTextAsync(
            "6 dari 6 kasus sesuai harapan.", new LocatorAssertionsToHaveTextOptions { Timeout = 60_000 });
        await Expect(page.Locator("[data-testid=lab-outcome]")).ToHaveCountAsync(6);
    }
}
