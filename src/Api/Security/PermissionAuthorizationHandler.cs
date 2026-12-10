using Microsoft.AspNetCore.Authorization;
using OrderManagement.Identity.Application.Auth.Tokens;

namespace OrderManagement.Api.Security;

/// <summary>Grants access when the access token carries the required permission. Role names are never checked.</summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);
        if (context.User.HasClaim(JwtClaims.Permission, requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
