using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.IntegrationTests.Api;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Auth;

/// <summary>Guards against an endpoint being added without deciding who may call it.</summary>
[Collection(ApiTests.Name)]
public sealed class EndpointAuthorizationTests(IntegrationApiFactory factory)
{
    private static readonly string[] s_anonymousAllowlist =
    [
        // "" is the redirect from the site root to the UI; "/app/..." serves the UI's static start page.
        "", "/app/{*path:nonfile}",
        "/auth/activate", "/auth/login", "/auth/refresh", "/auth/register", "/auth/reset-password", "/health/live", "/health/ready",
    ];

    private IEnumerable<RouteEndpoint> Endpoints => factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

    [Fact]
    public void EveryEndpoint_StatesItsAccessRuleExplicitly()
    {
        var undecided = Endpoints
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null && e.Metadata.GetMetadata<IAuthorizeData>() is null
                && e.Metadata.GetMetadata<AuthorizationPolicy>() is null)
            .Select(e => e.RoutePattern.RawText);

        undecided.ShouldBeEmpty();
        Endpoints.Count().ShouldBeGreaterThan(20);
    }

    [Fact]
    public void AnonymousEndpoints_AreExactlyTheAllowlist()
    {
        var anonymous = Endpoints
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => e.RoutePattern.RawText!.TrimEnd('/'))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        anonymous.ShouldBe(s_anonymousAllowlist);
    }
}
