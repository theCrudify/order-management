using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Api;

[Collection(ApiTests.Name)]
public sealed class HealthAndDocsTests(IntegrationApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Live_Returns200()
    {
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>(new Uri("/health/live", UriKind.Relative), Ct);

        body.GetProperty("status").GetString().ShouldBe("Healthy");
    }

    [Fact]
    public async Task Ready_ChecksTheDatabase()
    {
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>(new Uri("/health/ready", UriKind.Relative), Ct);

        body.GetProperty("status").GetString().ShouldBe("Healthy");
        body.GetProperty("checks")[0].GetProperty("name").GetString().ShouldBe("postgres");
    }

    [Fact]
    public async Task Responses_CarrySecurityHeaders()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        response.Headers.GetValues("X-Content-Type-Options").Single().ShouldBe("nosniff");
        response.Headers.GetValues("X-Frame-Options").Single().ShouldBe("DENY");
    }

    [Fact]
    public async Task Docs_AreOffUnlessEnabled()
    {
        // Signed in, so the answer is about the route itself rather than about missing credentials.
        using var client = await factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Docs_WhenEnabled_ServeOpenApiAndSwaggerUi()
    {
        await using var withDocs = factory.WithWebHostBuilder(b => b.UseSetting("ApiDocs:Enabled", "true"));
        using var client = withDocs.CreateClient();

        var openApi = await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), Ct);
        using var swagger = await client.GetAsync(new Uri("/swagger/index.html", UriKind.Relative), Ct);

        openApi.ShouldContain("Order Management API");
        openApi.ShouldContain("X-Correlation-ID");
        openApi.ShouldContain("\"bearerFormat\": \"JWT\"");
        openApi.ShouldContain("Requires permission `users.read`");
        foreach (var path in new[] { "/orders", "/orders/{id}", "/orders/{id}/status", "/orders/{id}/cancel", "/orders/{id}/history", "/products", "/products/{id}/restock", "/auth/login" })
        {
            openApi.ShouldContain($"\"{path}\": {{");
        }

        openApi.ShouldContain("Idempotency-Key");
        openApi.ShouldContain("If-Match");
        swagger.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
