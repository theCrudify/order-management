namespace OrderManagement.Contracts.Users;

public sealed record SetUserRolesRequest(IReadOnlyList<Guid> RoleIds);
