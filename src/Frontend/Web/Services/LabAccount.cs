using OrderManagement.Contracts.Auth;

namespace OrderManagement.Web.Services;

/// <summary>An account the lab signed in, with the token it sends for it.</summary>
/// <param name="Token">Null when signing in failed; <paramref name="Error"/> then says why.</param>
public sealed record LabAccount(string Email, string? Token, CurrentUserResponse? User, string? Error);
