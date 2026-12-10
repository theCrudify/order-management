using OrderManagement.Api.Middleware;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Api;

[Collection(ApiTests.Name)]
public sealed class CorrelationIdTests(IntegrationApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Text(Serilog.Events.LogEventPropertyValue value) =>
        value.ToString(null, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task SuppliedId_IsEchoed()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, "abc-123");

        using var response = await client.SendAsync(request, Ct);

        response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single().ShouldBe("abc-123");
    }

    [Fact]
    public async Task MissingId_IsGenerated()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Guid.TryParseExact(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single(), "N", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task RequestLog_CarriesTheSameIdAndNoCredentials()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/no-such-route-for-logging");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, "trace-me-42");
        request.Headers.Add("Authorization", "Bearer super-secret-token");

        using var response = await client.SendAsync(request, Ct);

        var requestLog = factory.Logs.Events.Single(e =>
            e.Properties.TryGetValue("RequestPath", out var path) && Text(path).Contains("no-such-route-for-logging", StringComparison.Ordinal));
        Text(requestLog.Properties["CorrelationId"]).ShouldBe("\"trace-me-42\"");
        requestLog.Properties.ShouldContainKey("StatusCode");
        requestLog.Properties.ShouldContainKey("Elapsed");
        factory.Logs.Events.ShouldNotContain(e =>
            e.RenderMessage(null).Contains("super-secret-token", StringComparison.Ordinal)
            || e.Properties.Values.Any(v => Text(v).Contains("super-secret-token", StringComparison.Ordinal)));
    }
}
