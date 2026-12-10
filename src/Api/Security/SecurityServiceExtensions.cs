using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Common.Application.Security;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.SharedKernel;

namespace OrderManagement.Api.Security;

public static class SecurityServiceExtensions
{
    public const string AuthRateLimitPolicy = "auth";

    public static IServiceCollection AddApiSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>().BindConfiguration(AuthOptions.SectionName);

        // The application refuses to start without a real signing key.
        services.AddOptions<JwtOptions>().BindConfiguration(JwtOptions.SectionName).ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearerOptions>();

        // Secure by default: an endpoint is open to anonymous callers only when it says so explicitly.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResultHandler>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();

        var permitLimit = configuration.GetValue("Auth:RateLimit:PermitLimit", 10);
        var windowSeconds = configuration.GetValue("Auth:RateLimit:WindowSeconds", 60);
        services.AddRateLimiter(options =>
        {
            // Only the anonymous sign-in endpoints are limited (password guessing). Order endpoints are never throttled here.
            options.AddPolicy(AuthRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromSeconds(windowSeconds), QueueLimit = 0 }));
            options.OnRejected = async (context, _) =>
            {
                var http = context.HttpContext;
                http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                http.Response.Headers.RetryAfter = windowSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                await http.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(new ProblemDetailsContext
                {
                    HttpContext = http,
                    ProblemDetails = Problems.Create(new ProblemDescriptor(
                        StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimited, "Too many requests", "Too many attempts. Wait a moment and try again.")),
                });
            };
        });
        return services;
    }
}
