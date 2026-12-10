namespace OrderManagement.Common.Application.Idempotency;

/// <summary>Stored outcome of a mutating request, keyed by operation scope and client-supplied key.</summary>
public sealed class IdempotencyRecord
{
    public const string StatusCompleted = "Completed";

    public required string Scope { get; init; }

    public required string Key { get; init; }

    /// <summary>SHA-256 (hex) of the canonical request body.</summary>
    public required string RequestHash { get; init; }

    public string Status { get; set; } = StatusCompleted;

    public int? ResponseStatusCode { get; set; }

    public string? ResponseBody { get; set; }

    public string? Location { get; set; }

    public string? ETag { get; set; }

    public Guid? ResourceId { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}
