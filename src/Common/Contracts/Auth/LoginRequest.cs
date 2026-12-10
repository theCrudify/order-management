namespace OrderManagement.Contracts.Auth;

public sealed record LoginRequest(string Email, string Password, bool UseCookie = false);
