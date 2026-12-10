using System.Security.Claims;
using OrderManagement.Common.Application.Security;
using OrderManagement.Identity.Application.Auth.Tokens;

namespace OrderManagement.Api.Security;

internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid Id => Guid.TryParse(Principal?.FindFirstValue(JwtClaims.Subject), out var id) ? id : Guid.Empty;

    public string Name => Principal?.FindFirstValue(JwtClaims.Name) ?? string.Empty;

    public Guid? SessionId => Guid.TryParse(Principal?.FindFirstValue(JwtClaims.SessionId), out var id) ? id : null;

    public IReadOnlyCollection<string> Roles => Values(JwtClaims.Role);

    public IReadOnlyCollection<string> Permissions => Values(JwtClaims.Permission);

    public bool HasPermission(string permission) => Principal?.HasClaim(JwtClaims.Permission, permission) == true;

    private string[] Values(string claimType) => Principal?.FindAll(claimType).Select(c => c.Value).ToArray() ?? [];
}
