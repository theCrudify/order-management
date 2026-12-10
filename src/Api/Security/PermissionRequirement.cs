using Microsoft.AspNetCore.Authorization;

namespace OrderManagement.Api.Security;

public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}
