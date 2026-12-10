using OrderManagement.SharedKernel;

namespace OrderManagement.Identity.Domain;

/// <summary>A person who can sign in. Customers and admins are both users; roles tell them apart.</summary>
public sealed class User
{
    public const int EmailMaxLength = 254;
    public const int FullNameMaxLength = 100;

    private readonly List<UserRole> _roles = [];

    private User()
    {
    }

    public Guid Id { get; private set; }

    public string Email { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    /// <summary>Null until the account is activated.</summary>
    public string? PasswordHash { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>Copied into access tokens; raising it invalidates every token issued before.</summary>
    public int TokenVersion { get; private set; }

    public int FailedLoginCount { get; private set; }

    public DateTimeOffset? LockoutUntil { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<UserRole> Roles => _roles;

    public static User Create(string email, string fullName, DateTimeOffset now, Guid? id = null)
    {
        return new User
        {
            Id = id ?? Guid.CreateVersion7(now),
            Email = NormalizeEmail(email),
            FullName = Guard.MaxLength(Guard.NotEmpty(fullName), FullNameMaxLength, nameof(fullName)),
            IsActive = true,
            TokenVersion = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public static string NormalizeEmail(string email)
    {
#pragma warning disable CA1308 // Email addresses are compared and stored in lower case by convention.
        return Guard.MaxLength(Guard.NotEmpty(email), EmailMaxLength, nameof(email)).ToLowerInvariant();
#pragma warning restore CA1308
    }

    public void UpdateProfile(string email, string fullName, DateTimeOffset now)
    {
        Email = NormalizeEmail(email);
        FullName = Guard.MaxLength(Guard.NotEmpty(fullName), FullNameMaxLength, nameof(fullName));
        UpdatedAt = now;
    }

    /// <summary>Sets a new password and signs the user out everywhere else.</summary>
    public void SetPassword(string passwordHash, DateTimeOffset now)
    {
        PasswordHash = Guard.NotEmpty(passwordHash);
        FailedLoginCount = 0;
        LockoutUntil = null;
        InvalidateTokens(now);
    }

    public void SetActive(bool isActive, DateTimeOffset now)
    {
        IsActive = isActive;
        InvalidateTokens(now);
    }

    public void RecordSuccessfulLogin(DateTimeOffset now)
    {
        FailedLoginCount = 0;
        LockoutUntil = null;
        LastLoginAt = now;
    }

    public void InvalidateTokens(DateTimeOffset now)
    {
        TokenVersion++;
        UpdatedAt = now;
    }

    public void ReplaceRoles(IEnumerable<Guid> roleIds, Guid? assignedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        _roles.Clear();
        _roles.AddRange(roleIds.Distinct().Select(roleId => new UserRole { UserId = Id, RoleId = roleId, AssignedByUserId = assignedBy, AssignedAt = now }));
        InvalidateTokens(now);
    }
}
