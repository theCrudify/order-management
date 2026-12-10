namespace OrderManagement.Common.Infrastructure.Persistence;

/// <summary>
/// The system clock rounded down to microseconds, which is what PostgreSQL stores. Without it a response
/// built from memory would show a timestamp a few hundred nanoseconds later than the same row read back.
/// </summary>
public sealed class DatabasePrecisionTimeProvider : TimeProvider
{
    private const long TicksPerMicrosecond = 10;

    public override DateTimeOffset GetUtcNow() => Truncate(base.GetUtcNow());

    public static DateTimeOffset Truncate(DateTimeOffset value) => value.AddTicks(-(value.Ticks % TicksPerMicrosecond));
}
