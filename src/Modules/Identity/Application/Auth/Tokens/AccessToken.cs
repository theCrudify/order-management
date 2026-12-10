
namespace OrderManagement.Identity.Application.Auth.Tokens;

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);
