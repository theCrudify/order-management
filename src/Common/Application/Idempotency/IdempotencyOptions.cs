namespace OrderManagement.Common.Application.Idempotency;

public sealed class IdempotencyOptions
{
    public const string SectionName = "Idempotency";

    /// <summary>How long a key keeps answering with the stored result. After that it counts as new.</summary>
    public int RetentionHours { get; set; } = 24;

    public bool CleanupEnabled { get; set; } = true;

    public int CleanupIntervalMinutes { get; set; } = 60;
}
