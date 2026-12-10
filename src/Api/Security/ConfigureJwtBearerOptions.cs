using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.Identity.Application.Users;
using OrderManagement.SharedKernel;

namespace OrderManagement.Api.Security;

internal sealed class ConfigureJwtBearerOptions(IOptions<JwtOptions> jwtOptions, IOptions<AuthOptions> authOptions, TimeProvider clock)
    : IConfigureNamedOptions<JwtBearerOptions>
{
    private static readonly TimeSpan s_clockSkew = TimeSpan.FromSeconds(30);

    public void Configure(JwtBearerOptions options) => Configure(JwtBearerDefaults.AuthenticationScheme, options);

    public void Configure(string? name, JwtBearerOptions options)
    {
        var jwt = jwtOptions.Value;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,

            // The current key plus any still-trusted previous keys, so a key can be rotated without signing everyone out.
            IssuerSigningKeys = [.. new[] { jwt.SigningKey }.Concat(jwt.PreviousSigningKeys).Select(k => new SymmetricSecurityKey(Encoding.UTF8.GetBytes(k)))],
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            LifetimeValidator = ValidateLifetime,
            NameClaimType = JwtClaims.Name,
            RoleClaimType = JwtClaims.Role,
        };
        options.Events = new JwtBearerEvents
        {
            OnAuthenticationFailed = context =>
            {
                if (context.Exception is SecurityTokenExpiredException)
                {
                    context.HttpContext.Items[ProblemAuthorizationResultHandler.FailureCodeItem] = ErrorCodes.TokenExpired;
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = RejectOutdatedTokenAsync,
        };
    }

    private bool ValidateLifetime(DateTime? notBefore, DateTime? expires, SecurityToken token, TokenValidationParameters parameters)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (expires is null || expires.Value + s_clockSkew < now)
        {
            throw new SecurityTokenExpiredException("The token has expired.");
        }

        return notBefore is null || notBefore.Value - s_clockSkew <= now;
    }

    /// <summary>A token is only as fresh as the user's token version: revoked access stops on the next request.</summary>
    private async Task RejectOutdatedTokenAsync(TokenValidatedContext context)
    {
        if (!authOptions.Value.ValidateTokenVersion)
        {
            return;
        }

        var principal = context.Principal;
        var users = context.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
        var state = Guid.TryParse(principal?.FindFirst(JwtClaims.Subject)?.Value, out var userId)
            ? await users.GetSecurityStateAsync(userId, context.HttpContext.RequestAborted)
            : null;
        var tokenVersion = principal?.FindFirst(JwtClaims.TokenVersion)?.Value;
        if (state is not { IsActive: true } || !string.Equals(tokenVersion, state.TokenVersion.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            context.HttpContext.Items[ProblemAuthorizationResultHandler.FailureCodeItem] = ErrorCodes.TokenStale;
            context.Fail("The token is older than the user's current access.");
        }
    }
}
