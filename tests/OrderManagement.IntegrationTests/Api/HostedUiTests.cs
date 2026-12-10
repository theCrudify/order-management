using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Api;

/// <summary>The browser UI is served under /app and must not change what the API paths answer.</summary>
[Collection(ApiTests.Name)]
public sealed class HostedUiTests(IntegrationApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Root_RedirectsToTheUi()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.GetAsync(new Uri("/", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location?.OriginalString.ShouldBe("/app/");
    }

    [Theory]
    [InlineData("/app/")]
    [InlineData("/app/orders/0193c1f0-0000-7000-8000-000000000001")]
    public async Task UiPaths_ServeTheStartPage_WithoutSigningIn(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("<base href=\"/app/\" />");
    }

    [Theory]
    [InlineData("/orders")]
    [InlineData("/products")]
    [InlineData("/tidak-ada")]
    [InlineData("/app/missing.js")]
    public async Task OtherPaths_NeverFallBackToTheStartPage(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }
}
