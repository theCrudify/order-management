using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrderManagement.Testing.Fixtures;

namespace OrderManagement.E2ETests;

/// <summary>The real application on a real port, plus one browser shared by all tests. A browser cannot talk to the in-memory test server.</summary>
public sealed class E2EApp : ApiFactory
{
    private readonly SemaphoreSlim _launching = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public E2EApp() => UseKestrel(0);

    /// <summary>"localhost", not the IP: browsers accept the Secure refresh cookie over plain HTTP only there.</summary>
    public string BaseUrl
    {
        get
        {
            var address = Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            return $"http://localhost:{new Uri(address).Port}";
        }
    }

    /// <summary>A new browser profile: its own cookies, so its own session.</summary>
    public async Task<IPage> NewPageAsync()
    {
        var browser = await BrowserAsync();
        var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = BaseUrl });
        context.SetDefaultTimeout(20_000);
        return await context.NewPageAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
        _launching.Dispose();
        await base.DisposeAsync();
    }

    private async Task<IBrowser> BrowserAsync()
    {
        await _launching.WaitAsync();
        try
        {
            _playwright ??= await Playwright.CreateAsync();

            // E2E_BROWSER_CHANNEL=chrome uses the Chrome already on the machine instead of Playwright's download.
            return _browser ??= await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Channel = Environment.GetEnvironmentVariable("E2E_BROWSER_CHANNEL"),
                Headless = !string.Equals(Environment.GetEnvironmentVariable("HEADED"), "1", StringComparison.Ordinal),
            });
        }
        finally
        {
            _launching.Release();
        }
    }
}
