using OrderManagement.Contracts.Users;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.Testing;
using Xunit;

namespace OrderManagement.IntegrationTests.Auth;

/// <summary>Every auth test starts from a freshly reset database with the standard <see cref="TestUsers"/>.</summary>
public abstract class AuthTestBase(IntegrationApiFactory factory) : IAsyncLifetime
{
    protected const string NewPassword = "Another-Passw0rd-2";

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected IntegrationApiFactory Factory { get; } = factory;

    public async ValueTask InitializeAsync()
    {
        await Factory.ResetDatabaseAsync();
        Factory.Logs.Clear();
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    protected async Task<OneTimeTokenResponse> IssueResetTokenAsync(TestUser target)
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        using var response = await admin.PostApiAsync($"/users/{target.Id}/password-reset-token");
        return await response.ReadAsync<OneTimeTokenResponse>(System.Net.HttpStatusCode.Created);
    }

    protected string AllLoggedText() => string.Join(
        '\n',
        Factory.Logs.Events.Select(e => e.RenderMessage(null) + " " + string.Join(' ', e.Properties.Select(p => p.Value.ToString(null, System.Globalization.CultureInfo.InvariantCulture))) + " " + e.Exception));
}
