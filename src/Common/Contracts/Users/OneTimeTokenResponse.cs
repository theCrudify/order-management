namespace OrderManagement.Contracts.Users;

/// <summary>Shown exactly once to the administrator, who hands it to the user. Only its hash is stored.</summary>
public sealed record OneTimeTokenResponse(string Token, DateTimeOffset ExpiresAt, string Purpose);
