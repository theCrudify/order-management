namespace OrderManagement.Contracts.Users;

public sealed record CreateUserRequest(string Email, string FullName, IReadOnlyList<Guid> RoleIds);
