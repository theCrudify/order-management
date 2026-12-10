using System.Diagnostics;
using Microsoft.Extensions.Options;
using OrderManagement.Common.Application;
using OrderManagement.Common.Application.Idempotency;
using OrderManagement.Identity.Application.Auth.Tokens;

namespace OrderManagement.Api.BackgroundJobs;

/// <summary>Periodically removes rows that can no longer matter: expired idempotency records and expired tokens.</summary>
public sealed partial class ExpiredDataCleanupService(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<IdempotencyOptions> options,
    ILogger<ExpiredDataCleanupService> logger) : BackgroundService
{
    private const int BatchSize = 1000;

    /// <summary>One cleanup pass.</summary>
    /// <returns>Rows deleted, or null when another instance is cleaning up right now.</returns>
    public async Task<int?> RunOnceAsync(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var deleted = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync<int?>(
            async ct =>
            {
                var records = services.GetRequiredService<IIdempotencyRepository>();
                if (!await records.TryLockCleanupAsync(ct))
                {
                    return null;
                }

                var now = clock.GetUtcNow();
                var total = 0;
                int batch;
                do
                {
                    batch = await records.DeleteExpiredAsync(now, BatchSize, ct);
                    total += batch;
                }
                while (batch == BatchSize);

                total += await services.GetRequiredService<IRefreshTokenRepository>().DeleteExpiredAsync(now, ct);
                total += await services.GetRequiredService<IOneTimeTokenRepository>().DeleteExpiredAsync(now, ct);
                return total;
            },
            cancellationToken);

        if (deleted is not null)
        {
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogCleanup(deleted.Value, elapsed);
        }

        return deleted;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.CleanupEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.CleanupIntervalMinutes), clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
#pragma warning disable CA1031 // A failed pass (database briefly away) must not stop later passes.
                catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogCleanupFailed(exception);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The host is shutting down.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "IdempotencyCleanup {Deleted} {Elapsed}")]
    private partial void LogCleanup(int deleted, double elapsed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cleanup of expired data failed; it will run again at the next interval")]
    private partial void LogCleanupFailed(Exception exception);
}
