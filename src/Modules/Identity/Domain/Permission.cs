namespace OrderManagement.Identity.Domain;

public sealed class Permission
{
    public required string Code { get; init; }

    public required string Description { get; set; }

    public required string GroupName { get; set; }
}
