
namespace OrderManagement.Common.Application.Idempotency;

public interface IIdempotencyRepository
{
    /// <summary>
    /// Claims the key inside the current transaction. If another transaction has claimed the same key and
    /// has not finished, this call waits for it: it then returns false when that one committed, or true
    /// when it rolled back. An expired record is taken over and counts as new.
    /// </summary>
    Task<bool> TryInsertAsync(string scope, string key, string requestHash, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken);

    Task<IdempotencyRecord?> GetAsync(string scope, string key, CancellationToken cancellationToken);

    Task CompleteAsync(
        string scope, string key, int statusCode, string responseBodyJson, Guid? resourceId, string? location, string? etag, CancellationToken cancellationToken);

    /// <summary>
    /// Lets only one instance of the application clean up at a time. The lock is held until the current
    /// transaction ends.
    /// </summary>
    /// <returns>False when another instance holds it.</returns>
    Task<bool> TryLockCleanupAsync(CancellationToken cancellationToken);

    Task<int> DeleteExpiredAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);
}
