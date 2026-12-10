namespace OrderManagement.Identity.Domain;

public sealed class RolePermission
{
    public required Guid RoleId { get; init; }

    public required string PermissionCode { get; init; }
}
