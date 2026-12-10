namespace OrderManagement.Identity.Infrastructure.Seeding;

public sealed record DemoAccount(Guid Id, string Email, string FullName, Guid RoleId);
