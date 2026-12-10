using System.Globalization;
using System.Net.Http.Json;
using Microsoft.Playwright;
using OrderManagement.Contracts.Orders;
using OrderManagement.Testing;
using Xunit;

namespace OrderManagement.E2ETests;

public abstract class E2ETestBase(E2EApp app) : IAsyncLifetime
{
    protected const string Address = "Jl. Merdeka No. 10, Bandung";
    private readonly List<IPage> _pages = [];

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected E2EApp App { get; } = app;

    public async ValueTask InitializeAsync() => await App.ResetDatabaseAsync();

    public async ValueTask DisposeAsync()
    {
        var failed = TestContext.Current.TestState?.Result == TestResult.Failed;
        foreach (var (page, index) in _pages.Select((p, i) => (p, i)))
        {
            if (failed)
            {
                // What each browser showed when the test failed, next to the test binaries.
                var name = $"{TestContext.Current.TestMethod?.MethodName}-{index}.png";
                await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(AppContext.BaseDirectory, "TestResults", "screenshots", name), FullPage = true });
            }

            await page.Context.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }

    protected static ILocator Actions(IPage page) => page.Locator("[data-testid=status-actions] button");

    protected static async Task OpenOrderAsync(IPage page, Guid orderId)
    {
        await page.GotoAsync($"/app/orders/{orderId}");
        await page.Locator("[data-testid=status-history] li").First.WaitForAsync();
    }

    /// <summary>Clicks an action button on the order page and confirms the dialog.</summary>
    protected static async Task ActAsync(IPage page, string targetStatus)
    {
        await page.ClickAsync($"[data-testid=action-{targetStatus}]");
        await page.ClickAsync("[data-testid=confirm-action]");
    }

    protected static async Task FillOrderFormAsync(IPage page, Guid productId, int quantity)
    {
        await page.GotoAsync("/app/orders/new");
        await page.Locator($"[data-testid=item-product-0] option[value='{productId}']").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached });
        await page.SelectOptionAsync("[data-testid=item-product-0]", productId.ToString());
        await page.FillAsync("[data-testid=item-quantity-0]", quantity.ToString(CultureInfo.InvariantCulture));
        await page.FillAsync("[data-testid=shipping-address]", Address);
        await page.Locator("[data-testid=shipping-address]").BlurAsync();
    }

    protected async Task<IPage> SignInAsync(TestUser user)
    {
        var page = await App.NewPageAsync();
        _pages.Add(page);
        await page.GotoAsync("/app/login");
        await page.FillAsync("#email", user.Email);
        await page.FillAsync("#password", TestUsers.Password);
        await page.ClickAsync("[data-testid=login-submit]");
        await page.WaitForSelectorAsync("[data-testid=current-user]");
        return page;
    }

    protected async Task<IPage> NewAnonymousPageAsync()
    {
        var page = await App.NewPageAsync();
        _pages.Add(page);
        return page;
    }

    protected async Task<Guid> SeedProductAsync(int stock, string name)
    {
        var id = Guid.NewGuid();
        await App.Database.ExecuteAsync(
            $"""
            INSERT INTO oms.products (id, name, stock_quantity, price, version, created_at, updated_at)
            VALUES ('{id}', '{name}', {stock}, 1000, 1, now(), now())
            """,
            Ct);
        return id;
    }

    protected Task<int> StockAsync(Guid productId) =>
        App.Database.ScalarAsync<int>($"SELECT stock_quantity FROM oms.products WHERE id = '{productId}'", Ct);

    protected Task<long> OrderCountAsync() => App.Database.ScalarAsync<long>("SELECT count(*) FROM oms.orders", Ct);

    /// <summary>Arranges an order through the API, so the test can start at the screen it is about.</summary>
    protected async Task<OrderResponse> CreateOrderAsync(TestUser customer, Guid productId, int quantity, string? status = null)
    {
        using var client = await App.CreateClientAsAsync(TestUsers.Admin1);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/orders")
        {
            Content = JsonContent.Create(new CreateOrderRequest(customer.Id, [new CreateOrderItemRequest(productId, quantity)], Address)),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var created = await client.SendAsync(request, Ct);
        created.EnsureSuccessStatusCode();
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>(Ct))!;
        if (status is not null)
        {
            using var changed = await client.PatchAsJsonAsync($"/orders/{order.Id}/status", new UpdateOrderStatusRequest(status), Ct);
            changed.EnsureSuccessStatusCode();
        }

        return order;
    }
}
