using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.SharedKernel;
using OrderManagement.Web.Pages;

namespace OrderManagement.Web.Tests.Pages;

public sealed class LoginTests : WebTestBase
{
    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    [Fact]
    public void SigningIn_AsksForACookieSession_KeepsTheTokenInMemory_AndOpensTheOrders()
    {
        Api.On(HttpMethod.Post, "/auth/login", _ => FakeApi.Json(Session("token-1")));
        var cut = Render<Login>();

        SignIn(cut);

        cut.WaitForAssertion(() => Navigation.Uri.ShouldEndWith("/orders"));
        Api.Sent(HttpMethod.Post, "/auth/login").ShouldHaveSingleItem().Body!.ShouldContain("\"useCookie\":true");
        Auth.AccessToken.ShouldBe("token-1");
        JSInterop.Invocations.ShouldBeEmpty("nothing may be written to browser storage");
    }

    [Theory]
    [InlineData("orders/new", "/orders/new")]
    [InlineData("https://evil.example/x", "/orders")]
    [InlineData("//evil.example/x", "/orders")]
    public void AfterSigningIn_OnlyAPathInsideTheAppIsFollowed(string returnUrl, string expectedEnd)
    {
        Api.On(HttpMethod.Post, "/auth/login", _ => FakeApi.Json(Session("token-1")));
        Navigation.NavigateTo("login?returnUrl=" + Uri.EscapeDataString(returnUrl));
        var cut = Render<Login>();

        SignIn(cut);

        cut.WaitForAssertion(() => Navigation.Uri.ShouldBe("http://localhost" + expectedEnd));
    }

    [Fact]
    public void WrongPassword_ShowsTheServerMessage_AndStaysOnThePage()
    {
        Api.On(HttpMethod.Post, "/auth/login", _ => FakeApi.Problem(401, ErrorCodes.InvalidCredentials, "Email or password is incorrect."));
        var cut = Render<Login>();

        SignIn(cut);

        cut.WaitForAssertion(() => cut.Find("[data-testid=api-error-message]").TextContent.ShouldBe("Email or password is incorrect."));
        Auth.User.ShouldBeNull();
    }

    private static void SignIn(IRenderedComponent<Login> cut)
    {
        cut.Find("#email").Change("user@demo.local");
        cut.Find("#password").Change("a-password");
        cut.Find("form").Submit();
    }
}
