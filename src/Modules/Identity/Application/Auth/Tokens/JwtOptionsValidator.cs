using System.Text;
using Microsoft.Extensions.Options;

namespace OrderManagement.Identity.Application.Auth.Tokens;

public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    private static readonly string[] s_placeholders = ["change-me", "changeme", "your-signing-key", "<signing-key>", "secret"];

    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var key = options.SigningKey ?? string.Empty;
        if (Encoding.UTF8.GetByteCount(key) < JwtOptions.MinimumKeyBytes)
        {
            return ValidateOptionsResult.Fail($"Auth:Jwt:SigningKey must be at least {JwtOptions.MinimumKeyBytes} bytes. Set it through user-secrets or the Auth__Jwt__SigningKey environment variable.");
        }

        if (s_placeholders.Any(p => key.Contains(p, StringComparison.OrdinalIgnoreCase)) || key.Distinct().Count() < 8)
        {
            return ValidateOptionsResult.Fail("Auth:Jwt:SigningKey still looks like a placeholder. Generate a random value.");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer) || string.IsNullOrWhiteSpace(options.Audience))
        {
            return ValidateOptionsResult.Fail("Auth:Jwt:Issuer and Auth:Jwt:Audience are required.");
        }

        return options.AccessTokenMinutes is < 1 or > 120 || options.RefreshTokenDays is < 1 or > 90
            ? ValidateOptionsResult.Fail("Auth:Jwt token lifetimes are out of range.")
            : ValidateOptionsResult.Success;
    }
}
