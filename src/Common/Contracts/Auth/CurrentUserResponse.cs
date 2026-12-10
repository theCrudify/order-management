namespace OrderManagement.Contracts.Auth;

public sealed record CurrentUserResponse(Guid Id, string Email, string FullName, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions);
