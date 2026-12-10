using Bunit;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Contracts.Auth;
using OrderManagement.Web.Services;

namespace OrderManagement.Web.Tests;

/// <summary>Renders pages with the real client and auth state on top of a fake server.</summary>
public abstract class WebTestBase : BunitContext
{
    protected static readonly Guid UserId = new("30000000-0000-0000-0000-000000000011");

    protected WebTestBase()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddScoped(_ => new HttpClient(Api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddScoped<AuthState>();
        Services.AddScoped<ApiClient>();
    }

    protected FakeApi Api { get; } = new();

    protected AuthState Auth => Services.GetRequiredService<AuthState>();

    protected static AuthResponse Session(string accessToken, params string[] permissions) => new(
        accessToken, "Bearer", 900, RefreshToken: null, new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero),
        new CurrentUserResponse(UserId, "user@demo.local", "Toko Sumber Rejeki", ["Customer"], permissions));

    protected async Task SignInAsync(params string[] permissions)
    {
        Api.On(HttpMethod.Post, "/auth/login", _ => FakeApi.Json(Session("token-1", permissions)));
        (await Auth.LoginAsync("user@demo.local", "irrelevant")).ShouldBeNull();
    }
}
