using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Application.Idempotency;
using OrderManagement.Common.Infrastructure.Persistence;

namespace OrderManagement.Common.Infrastructure.Idempotency;

public sealed class IdempotencyRepository(DbContext db) : IIdempotencyRepository
{
    private const string InProgress = "InProgress";

    // Any fixed number works; every instance of the application must use the same one.
    private const long CleanupLockId = 7_246_001;

    public async Task<bool> TryInsertAsync(
        string scope, string key, string requestHash, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        // The primary key (scope, key) does the work. A second transaction inserting the same key blocks on
        // the first one's uncommitted row. Once that commits, this statement sees the conflict and, because
        // the row has not expired, updates nothing and returns no row. If the first one rolls back, the
        // insert simply goes through.
        var claimed = await db.QueryRawAsync(
            $"""
            INSERT INTO oms.idempotency_records (scope, key, request_hash, status, created_at, expires_at)
            VALUES ({scope}, {key}, {requestHash}, {InProgress}, {now}, {expiresAt})
            ON CONFLICT (scope, key) DO UPDATE
                SET request_hash = EXCLUDED.request_hash, status = EXCLUDED.status, created_at = EXCLUDED.created_at, expires_at = EXCLUDED.expires_at,
                    response_status_code = NULL, response_body = NULL, resource_id = NULL, location = NULL, etag = NULL
                WHERE idempotency_records.expires_at < {now}
            RETURNING 1
            """,
            reader => reader.GetInt32(0),
            cancellationToken);
        return claimed.Count == 1;
    }

    public Task<IdempotencyRecord?> GetAsync(string scope, string key, CancellationToken cancellationToken) =>
        db.Set<IdempotencyRecord>().AsNoTracking().FirstOrDefaultAsync(r => r.Scope == scope && r.Key == key, cancellationToken);

    public Task CompleteAsync(
        string scope, string key, int statusCode, string responseBodyJson, Guid? resourceId, string? location, string? etag, CancellationToken cancellationToken) =>
        db.Set<IdempotencyRecord>()
            .Where(r => r.Scope == scope && r.Key == key)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Status, IdempotencyRecord.StatusCompleted)
                    .SetProperty(r => r.ResponseStatusCode, statusCode)
                    .SetProperty(r => r.ResponseBody, responseBodyJson)
                    .SetProperty(r => r.ResourceId, resourceId)
                    .SetProperty(r => r.Location, location)
                    .SetProperty(r => r.ETag, etag),
                cancellationToken);

    public async Task<bool> TryLockCleanupAsync(CancellationToken cancellationToken)
    {
        // Transaction-level advisory lock: released on commit or rollback, so it also works behind a
        // transaction-mode connection pooler where session-level locks do not.
        var locked = await db.QueryRawAsync($"SELECT pg_try_advisory_xact_lock({CleanupLockId})", reader => reader.GetBoolean(0), cancellationToken);
        return locked[0];
    }

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM oms.idempotency_records
            WHERE ctid IN (SELECT ctid FROM oms.idempotency_records WHERE expires_at < {now} LIMIT {batchSize})
            """,
            cancellationToken);
}
