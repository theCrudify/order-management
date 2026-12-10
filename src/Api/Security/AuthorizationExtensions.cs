using OrderManagement.Identity.Application.Auth.Tokens;

namespace OrderManagement.Api.Security;

public static class AuthorizationExtensions
{
    /// <summary>
    /// Requires at least one of <paramref name="permissions"/>. Used where the precise rule depends on the
    /// resource or the request body (own versus any); the service then applies that rule.
    /// </summary>
    public static TBuilder RequireAnyPermission<TBuilder>(this TBuilder builder, params string[] permissions)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => permissions.Any(p => context.User.HasClaim(JwtClaims.Permission, p))))
            .WithMetadata(new RequiredPermissionMetadata(string.Join(" or ", permissions)))
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    /// <summary>Requires a signed-in caller whose token carries <paramref name="permission"/>.</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(permission)))
            .WithMetadata(new RequiredPermissionMetadata(permission))
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
