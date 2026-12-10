
namespace OrderManagement.Identity.Application.Auth;

public sealed record FailedLoginState(int FailedLoginCount, DateTimeOffset? LockoutUntil);
