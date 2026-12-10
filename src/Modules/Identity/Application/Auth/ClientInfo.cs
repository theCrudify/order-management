
namespace OrderManagement.Identity.Application.Auth;

/// <summary>Where a sign-in came from; stored with the session so users can recognise their devices.</summary>
public sealed record ClientInfo(string? IpAddress, string? UserAgent);
