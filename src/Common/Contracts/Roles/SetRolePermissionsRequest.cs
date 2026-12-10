namespace OrderManagement.Contracts.Roles;

public sealed record SetRolePermissionsRequest(IReadOnlyList<string> PermissionCodes);
