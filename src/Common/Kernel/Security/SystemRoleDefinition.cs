namespace OrderManagement.SharedKernel.Security;

public sealed record SystemRoleDefinition(Guid Id, string Name, string Description, IReadOnlyList<string> Permissions);
