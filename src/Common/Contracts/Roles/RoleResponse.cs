namespace OrderManagement.Contracts.Roles;

public sealed record RoleResponse(Guid Id, string Name, string? Description, bool IsSystem, IReadOnlyList<string> Permissions);
