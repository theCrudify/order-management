using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.Identity.Domain;
using OrderManagement.Identity.Infrastructure;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Security;

public sealed class TokenAndPasswordTests : IDisposable
{
    private static readonly string s_key = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    private readonly AdjustableTimeProvider _clock = new();
    private readonly ServiceProvider _services;

    public TokenAndPasswordTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddIdentityModule();
        services.Configure<JwtOptions>(o => o.SigningKey = s_key);
        _services = services.BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public void AccessToken_CarriesIdentityRolesPermissionsAndVersion_AndNothingSecret()
    {
        var now = _clock.GetUtcNow();
        var user = User.Create("Ayu@Example.com", "Ayu", now);
        user.SetPassword("hash-that-must-not-leak", now);
        var sessionId = Guid.NewGuid();
        var profile = new AccessProfile(user, [SystemRoles.Admin, SystemRoles.Warehouse], [Permissions.OrdersReadAll, Permissions.ProductsRestock]);

        var issued = _services.GetRequiredService<ITokenService>().CreateAccessToken(profile, sessionId);

        var token = new JsonWebToken(issued.Value);
        token.Alg.ShouldBe("HS256");
        token.Subject.ShouldBe(user.Id.ToString());
        token.GetClaim(JwtClaims.Email).Value.ShouldBe("ayu@example.com");
        token.Claims.Where(c => c.Type == JwtClaims.Role).Select(c => c.Value).ShouldBe([SystemRoles.Admin, SystemRoles.Warehouse]);
        token.Claims.Where(c => c.Type == JwtClaims.Permission).Select(c => c.Value).ShouldBe([Permissions.OrdersReadAll, Permissions.ProductsRestock]);
        token.GetClaim(JwtClaims.TokenVersion).Value.ShouldBe(user.TokenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        token.GetClaim(JwtClaims.SessionId).Value.ShouldBe(sessionId.ToString());
        token.Issuer.ShouldBe(_services.GetRequiredService<IOptions<JwtOptions>>().Value.Issuer);
        (token.ValidTo - now.UtcDateTime).ShouldBeInRange(TimeSpan.FromMinutes(14.9), TimeSpan.FromMinutes(15.1));
        issued.ExpiresAt.ShouldBe(now.AddMinutes(15), TimeSpan.FromSeconds(1));
        issued.Value.ShouldNotContain("hash-that-must-not-leak");
        token.Claims.ShouldNotContain(c => c.Type.Contains("password", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TwoTokensForTheSameUser_HaveDifferentIds()
    {
        var profile = new AccessProfile(User.Create("a@example.com", "A", _clock.GetUtcNow()), [], []);
        var tokens = _services.GetRequiredService<ITokenService>();

        var first = new JsonWebToken(tokens.CreateAccessToken(profile, Guid.NewGuid()).Value);
        var second = new JsonWebToken(tokens.CreateAccessToken(profile, Guid.NewGuid()).Value);

        first.Id.ShouldNotBe(second.Id);
    }

    [Fact]
    public void PasswordHasher_SaltsVerifiesAndSurvivesAMissingHash()
    {
        var hasher = _services.GetRequiredService<IPasswordHasher>();

        var hash = hasher.Hash("Correct-Horse-1");

        hash.ShouldNotContain("Correct-Horse-1");
        hasher.Hash("Correct-Horse-1").ShouldNotBe(hash);
        hasher.Verify(hash, "Correct-Horse-1").ShouldBeTrue();
        hasher.Verify(hash, "correct-horse-1").ShouldBeFalse();
        hasher.Verify(null, "Correct-Horse-1").ShouldBeFalse();
    }

    [Fact]
    public void OpaqueTokens_AreRandom_AndOnlyTheirHashIsStored()
    {
        var first = TokenGenerator.NewToken();

        first.Length.ShouldBeGreaterThanOrEqualTo(43);
        TokenGenerator.NewToken().ShouldNotBe(first);
        TokenGenerator.Hash(first).ShouldBe(TokenGenerator.Hash(first));
        TokenGenerator.Hash(first).ShouldMatch("^[0-9a-f]{64}$");
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("too-short-key", false)]
    [InlineData("change-me-change-me-change-me-change-me", false)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]
    [InlineData(null, true)]
    public void JwtOptions_RejectMissingShortOrPlaceholderKeys(string? key, bool expectedValid)
    {
        var options = new JwtOptions { SigningKey = key ?? s_key };

        new JwtOptionsValidator().Validate(name: null, options).Succeeded.ShouldBe(expectedValid);
    }
}
