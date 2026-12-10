
namespace OrderManagement.Identity.Application.Auth;

public sealed record UserSecurityState(int TokenVersion, bool IsActive);
