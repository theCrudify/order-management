namespace OrderManagement.Identity.Domain;

public sealed class UserRole
{
    public required Guid UserId { get; init; }

    public required Guid RoleId { get; init; }

    public Guid? AssignedByUserId { get; init; }

    public required DateTimeOffset AssignedAt { get; init; }

    public Role? Role { get; init; }
}
