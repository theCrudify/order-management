namespace OrderManagement.Contracts.Users;

public sealed record UserResponse(
    Guid Id,
    string Email,
    string FullName,
    bool IsActive,
    bool IsActivated,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt);
