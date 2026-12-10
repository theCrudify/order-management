namespace OrderManagement.Contracts.Auth;

public sealed record ActivateAccountRequest(string Token, string Password);
