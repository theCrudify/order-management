using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Application.Auth;

public sealed record AccessProfile(User User, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions);
