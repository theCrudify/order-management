using OrderManagement.Common.Infrastructure.Persistence;

namespace OrderManagement.Testing;

/// <summary>The real clock plus an offset, so a test can jump ahead (token expiry, lockout) without waiting.</summary>
public sealed class AdjustableTimeProvider : TimeProvider
{
    private long _offsetTicks;

    public override DateTimeOffset GetUtcNow() =>
        DatabasePrecisionTimeProvider.Truncate(base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks)));

    public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);

    public void Reset() => Interlocked.Exchange(ref _offsetTicks, 0);
}
