using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OrderManagement.Identity.Application.Auth.Tokens;

namespace OrderManagement.Testing;

/// <summary>Builds deliberately wrong access tokens for negative tests. Valid tokens come from the real token service.</summary>
public sealed class TokenForge(JwtOptions options, TimeProvider clock)
{
    public string Expired(TestUser user) => Create(user, expiresIn: TimeSpan.FromMinutes(-5));

    public string WrongSignature(TestUser user) => Create(user, signingKey: new string('x', 20) + Guid.NewGuid().ToString("N"));

    public string WrongIssuer(TestUser user) => Create(user, issuer: "someone-else");

    public string WrongAudience(TestUser user) => Create(user, audience: "another-audience");

    public string StaleVersion(TestUser user) => Create(user, tokenVersion: 0);

    /// <summary>A structurally valid token whose header says no signature is needed.</summary>
    public string WithoutSignature(TestUser user)
    {
        var now = clock.GetUtcNow();
        var header = JsonSerializer.Serialize(new Dictionary<string, object>(StringComparer.Ordinal) { ["alg"] = "none", ["typ"] = "JWT" });
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [JwtClaims.Subject] = user.Id.ToString(),
            [JwtClaims.TokenVersion] = 1,
            ["iss"] = options.Issuer,
            ["aud"] = options.Audience,
            ["exp"] = now.AddMinutes(10).ToUnixTimeSeconds(),
        });
        return $"{Encode(header)}.{Encode(payload)}.";
    }

    public string Create(
        TestUser user,
        TimeSpan? expiresIn = null,
        string? signingKey = null,
        string? issuer = null,
        string? audience = null,
        int tokenVersion = 1,
        params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(user);
        var now = clock.GetUtcNow();
        var expires = now + (expiresIn ?? TimeSpan.FromMinutes(10));
        var notBefore = expires < now ? expires.AddMinutes(-10) : now;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer ?? options.Issuer,
            Audience = audience ?? options.Audience,
            IssuedAt = notBefore.UtcDateTime,
            NotBefore = notBefore.UtcDateTime,
            Expires = expires.UtcDateTime,
            Claims = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [JwtClaims.Subject] = user.Id.ToString(),
                [JwtClaims.Name] = user.FullName,
                [JwtClaims.Permission] = permissions,
                [JwtClaims.TokenVersion] = tokenVersion,
                [JwtClaims.SessionId] = Guid.NewGuid().ToString(),
            },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey ?? options.SigningKey)), SecurityAlgorithms.HmacSha256),
        });
    }

    private static string Encode(string json) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(json));
}
