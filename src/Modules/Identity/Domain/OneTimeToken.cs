
namespace OrderManagement.Identity.Domain;

public sealed class OneTimeToken
{
    public required Guid Id { get; init; }

    public required Guid UserId { get; init; }

    public required OneTimeTokenPurpose Purpose { get; init; }

    public required string TokenHash { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? UsedAt { get; set; }

    public Guid? CreatedByUserId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
