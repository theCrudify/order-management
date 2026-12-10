using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Infrastructure.Persistence;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Infrastructure.Persistence;

internal sealed class OneTimeTokenRepository(DbContext db) : IOneTimeTokenRepository
{
    public void Add(OneTimeToken token) => db.Set<OneTimeToken>().Add(token);

    public async Task<Guid?> TryConsumeAsync(string tokenHash, OneTimeTokenPurpose purpose, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var purposeName = purpose.ToString();
        var rows = await db.QueryRawAsync(
            $"""
            UPDATE oms.one_time_tokens SET used_at = {now}
            WHERE token_hash = {tokenHash} AND purpose = {purposeName} AND used_at IS NULL AND expires_at > {now}
            RETURNING user_id
            """,
            r => r.GetGuid(0),
            cancellationToken);
        return rows.Count == 1 ? rows[0] : null;
    }

    public Task InvalidateAsync(Guid userId, OneTimeTokenPurpose purpose, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Set<OneTimeToken>().Where(t => t.UserId == userId && t.Purpose == purpose && t.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Set<OneTimeToken>().Where(t => t.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
}
