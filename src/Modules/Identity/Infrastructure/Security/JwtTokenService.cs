using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Application.Auth.Tokens;

namespace OrderManagement.Identity.Infrastructure.Security;

internal sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider clock) : ITokenService
{
    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken CreateAccessToken(AccessProfile profile, Guid sessionId)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(settings.AccessTokenMinutes);

        // Identity, roles and permissions only. Nothing sensitive: a JWT is readable by whoever holds it.
        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [JwtClaims.Subject] = profile.User.Id.ToString(),
            [JwtClaims.Email] = profile.User.Email,
            [JwtClaims.Name] = profile.User.FullName,
            [JwtClaims.Role] = profile.Roles,
            [JwtClaims.Permission] = profile.Permissions,
            [JwtClaims.TokenVersion] = profile.User.TokenVersion,
            [JwtClaims.SessionId] = sessionId.ToString(),
            [JwtClaims.TokenId] = Guid.NewGuid().ToString("N"),
        };

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Claims = claims,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)), SecurityAlgorithms.HmacSha256),
        });
        return new AccessToken(token, expires);
    }
}
