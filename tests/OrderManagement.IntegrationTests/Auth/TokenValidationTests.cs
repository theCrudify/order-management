using System.Net;
using Microsoft.Extensions.Options;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Auth;

[Collection(ApiTests.Name)]
public sealed class TokenValidationTests(IntegrationApiFactory factory) : AuthTestBase(factory)
{
    [Theory]
    [InlineData("missing", ErrorCodes.Unauthenticated)]
    [InlineData("garbage", ErrorCodes.Unauthenticated)]
    [InlineData("wrong-signature", ErrorCodes.Unauthenticated)]
    [InlineData("wrong-issuer", ErrorCodes.Unauthenticated)]
    [InlineData("wrong-audience", ErrorCodes.Unauthenticated)]
    [InlineData("alg-none", ErrorCodes.Unauthenticated)]
    [InlineData("expired", ErrorCodes.TokenExpired)]
    [InlineData("stale-version", ErrorCodes.TokenStale)]
    public async Task BadToken_Is401WithASpecificCode(string kind, string expectedCode)
    {
        var forge = Factory.TokenForge;
        var user = TestUsers.Admin1;
        var token = kind switch
        {
            "missing" => null,
            "garbage" => "not.a.token",
            "wrong-signature" => forge.WrongSignature(user),
            "wrong-issuer" => forge.WrongIssuer(user),
            "wrong-audience" => forge.WrongAudience(user),
            "alg-none" => forge.WithoutSignature(user),
            "expired" => forge.Expired(user),
            _ => forge.StaleVersion(user),
        };
        using var client = Factory.CreateAnonymousClient();

        using var response = await client.GetApiAsync("/auth/me", token);

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, expectedCode);
        response.Headers.WwwAuthenticate.ToString().ShouldBe("Bearer");
    }

    [Fact]
    public async Task ForgedTokenWithValidShape_IsAccepted_SoTheNegativeCasesProveSomething()
    {
        using var client = Factory.CreateAnonymousClient();

        await client.GetApiAsync("/auth/me", Factory.TokenForge.Create(TestUsers.Admin1)).ShouldBeAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AccessToken_StopsWorkingAfterFifteenMinutes()
    {
        using var client = Factory.CreateAnonymousClient();
        var token = await Factory.CreateAccessTokenAsync(TestUsers.Admin1.Id);
        await client.GetApiAsync("/auth/me", token).ShouldBeAsync(HttpStatusCode.OK);

        Factory.Clock.Advance(TimeSpan.FromMinutes(16));

        await client.GetApiAsync("/auth/me", token).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.TokenExpired);
    }

    [Fact]
    public async Task AnonymousCaller_GetsNoHintAboutWhichRoutesExist()
    {
        using var client = Factory.CreateAnonymousClient();

        await client.GetApiAsync("/no-such-route").ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await client.GetApiAsync("/users").ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
    }

    [Fact]
    public async Task Application_RefusesToStartWithoutARealSigningKey()
    {
        await using var misconfigured = Factory.WithWebHostBuilder(b => b.UseSetting("Auth:Jwt:SigningKey", "change-me"));

        Should.Throw<OptionsValidationException>(() => misconfigured.CreateClient()).Message.ShouldContain("Auth:Jwt:SigningKey");
    }
}
