namespace OrderManagement.Contracts.Auth;

/// <summary><c>RefreshToken</c> is null when it was delivered as an HttpOnly cookie instead.</summary>
public sealed record AuthResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    string? RefreshToken,
    DateTimeOffset RefreshExpiresAt,
    CurrentUserResponse User);
