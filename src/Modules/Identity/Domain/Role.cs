using OrderManagement.SharedKernel;

namespace OrderManagement.Identity.Domain;

public sealed class Role
{
    public const int NameMaxLength = 50;
    public const int DescriptionMaxLength = 200;

    private readonly List<RolePermission> _permissions = [];

    private Role()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public bool IsSystem { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<RolePermission> Permissions => _permissions;

    public static Role Create(string name, string? description, bool isSystem, DateTimeOffset now, Guid? id = null)
    {
        return new Role
        {
            Id = id ?? Guid.CreateVersion7(now),
            Name = Guard.MaxLength(Guard.NotEmpty(name), NameMaxLength, nameof(name)),
            Description = description,
            IsSystem = isSystem,
            CreatedAt = now,
        };
    }

    public void Update(string name, string? description)
    {
        Name = Guard.MaxLength(Guard.NotEmpty(name), NameMaxLength, nameof(name));
        Description = description;
    }

    public void ReplacePermissions(IEnumerable<string> permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);
        _permissions.Clear();
        _permissions.AddRange(permissionCodes.Distinct(StringComparer.Ordinal).Select(code => new RolePermission { RoleId = Id, PermissionCode = code }));
    }
}
