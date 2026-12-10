namespace OrderManagement.Identity.Domain;

/// <summary>One link in a chain of single-use refresh tokens. Only the hash of the token is stored.</summary>
public sealed class RefreshToken
{
    public required Guid Id { get; init; }

    public required Guid UserId { get; init; }

    /// <summary>Shared by every token descended from the same login; this is the "session".</summary>
    public required Guid FamilyId { get; init; }

    public required string TokenHash { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? ReplacedById { get; set; }

    public string? CreatedIp { get; init; }

    public string? UserAgent { get; init; }
}
