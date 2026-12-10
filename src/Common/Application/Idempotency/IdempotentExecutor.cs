using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderManagement.SharedKernel.Exceptions;

namespace OrderManagement.Common.Application.Idempotency;

/// <summary>
/// Runs an operation at most once per idempotency key. The key is claimed and the operation executed in
/// ONE transaction, which gives three guarantees without any in-memory lock:
/// a retry after success gets the stored response; two requests with the same key arriving together are
/// serialised by the primary key (the second waits, then replays); and when the operation fails the claim
/// rolls back with it, so the client may retry the same key.
/// </summary>
public sealed partial class IdempotentExecutor(
    IIdempotencyRepository records,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IOptions<IdempotencyOptions> options,
    ILogger<IdempotentExecutor> logger)
{
    private static readonly Meter s_meter = new("OrderManagement.Idempotency");
    private static readonly Counter<long> s_replays = s_meter.CreateCounter<long>("oms.idempotency.replays");
    private static readonly Counter<long> s_reused = s_meter.CreateCounter<long>("oms.idempotency.reused");

    public async Task<IdempotentResult<TResponse>> ExecuteAsync<TRequest, TResponse>(
        IdempotencyContext context,
        TRequest request,
        Func<CancellationToken, Task<OperationResult<TResponse>>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(operation);
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(ct => ExecuteWithinTransactionAsync(context, request, operation, ct), cancellationToken);
        }
        catch (IdempotencyKeyReusedException)
        {
            s_reused.Add(1, OperationTag(context));
            LogKeyReused(context.Scope, context.Key);
            throw;
        }
    }

    private static KeyValuePair<string, object?> OperationTag(IdempotencyContext context) => new("scope", context.Scope.Split(':')[0]);

    private async Task<IdempotentResult<TResponse>> ExecuteWithinTransactionAsync<TRequest, TResponse>(
        IdempotencyContext context,
        TRequest request,
        Func<CancellationToken, Task<OperationResult<TResponse>>> operation,
        CancellationToken cancellationToken)
    {
        if (context.Key is not { } key)
        {
            // The header is optional here and was not sent: same code path, just nothing to remember.
            var plain = await operation(cancellationToken);
            return new(plain.StatusCode, plain.Body, plain.Location, plain.ETag, IsReplay: false);
        }

        var hash = RequestHasher.Compute(context.Scope, request);
        var now = clock.GetUtcNow();
        if (!await records.TryInsertAsync(context.Scope, key, hash, now, now.AddHours(options.Value.RetentionHours), cancellationToken))
        {
            // Read with a new statement, so under READ COMMITTED it sees the record the other request just committed.
            var record = await records.GetAsync(context.Scope, key, cancellationToken)
                ?? throw new ConcurrencyConflictException("The earlier request with this idempotency key is no longer available. Send the request again.");
            if (!string.Equals(record.RequestHash, hash, StringComparison.Ordinal))
            {
                throw new IdempotencyKeyReusedException(key);
            }

            s_replays.Add(1, OperationTag(context));
            LogReplay(context.Scope, key, record.ResourceId);
            var body = JsonSerializer.Deserialize<TResponse>(record.ResponseBody!, JsonSerializerOptions.Web)!;
            return new(record.ResponseStatusCode!.Value, body, record.Location, record.ETag, IsReplay: true);
        }

        LogKeyAccepted(context.Scope, key);
        var result = await operation(cancellationToken);
        await records.CompleteAsync(
            context.Scope, key, result.StatusCode, JsonSerializer.Serialize(result.Body, JsonSerializerOptions.Web), result.ResourceId, result.Location, result.ETag, cancellationToken);
        return new(result.StatusCode, result.Body, result.Location, result.ETag, IsReplay: false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "IdempotencyKeyAccepted {Scope} {Key}")]
    private partial void LogKeyAccepted(string scope, string key);

    [LoggerMessage(Level = LogLevel.Information, Message = "IdempotentReplay {Scope} {Key} {ResourceId}")]
    private partial void LogReplay(string scope, string key, Guid? resourceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "IdempotencyKeyReused {Scope} {Key}")]
    private partial void LogKeyReused(string scope, string? key);
}
