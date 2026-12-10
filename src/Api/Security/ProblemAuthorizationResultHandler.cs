using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.SharedKernel;

namespace OrderManagement.Api.Security;

/// <summary>Turns "not signed in" and "not allowed" into the same error shape as every other failure.</summary>
internal sealed partial class ProblemAuthorizationResultHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<ProblemAuthorizationResultHandler> logger) : IAuthorizationMiddlewareResultHandler
{
    public const string FailureCodeItem = "AuthFailureCode";

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Succeeded)
        {
            await next(context);
            return;
        }

        ProblemDescriptor descriptor;
        if (authorizeResult.Challenged)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
            descriptor = (context.Items[FailureCodeItem] as string) switch
            {
                ErrorCodes.TokenExpired => new(StatusCodes.Status401Unauthorized, ErrorCodes.TokenExpired, "Token expired", "The access token has expired. Refresh it and retry."),
                ErrorCodes.TokenStale => new(StatusCodes.Status401Unauthorized, ErrorCodes.TokenStale, "Token outdated", "Your access changed since this token was issued. Refresh it and retry."),
                _ => new(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthenticated, "Authentication required", "Sign in and send the access token as a Bearer token."),
            };
        }
        else
        {
            var required = context.GetEndpoint()?.Metadata.GetMetadata<RequiredPermissionMetadata>()?.Permission;
            LogAccessDenied(context.User.FindFirst(JwtClaims.Subject)?.Value, required, context.Request.Path);
            descriptor = new(
                StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "Forbidden", "You do not have permission to perform this action.",
                required is null ? null : new Dictionary<string, object?>(StringComparer.Ordinal) { ["requiredPermission"] = required });
        }

        context.Response.StatusCode = descriptor.Status;
        await problemDetailsService.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = Problems.Create(descriptor) });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "AccessDenied {UserId} {Permission} {Path}")]
    private partial void LogAccessDenied(string? userId, string? permission, PathString path);
}
