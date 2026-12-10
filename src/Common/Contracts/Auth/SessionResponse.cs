namespace OrderManagement.Contracts.Auth;

public sealed record SessionResponse(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, string? Ip, string? UserAgent, bool IsCurrent);
