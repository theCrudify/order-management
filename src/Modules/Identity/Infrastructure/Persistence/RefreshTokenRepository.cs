using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Infrastructure.Persistence;
using OrderManagement.Contracts.Auth;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Infrastructure.Persistence;

internal sealed class RefreshTokenRepository(DbContext db) : IRefreshTokenRepository
{
    public void Add(RefreshToken token) => db.Set<RefreshToken>().Add(token);

    public async Task<ConsumedRefreshToken?> TryConsumeAsync(string tokenHash, Guid replacedById, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The WHERE clause is the lock: of any number of concurrent callers, exactly one updates the row.
        var rows = await db.QueryRawAsync(
            $"""
            UPDATE oms.refresh_tokens SET revoked_at = {now}, replaced_by_id = {replacedById}
            WHERE token_hash = {tokenHash} AND revoked_at IS NULL AND expires_at > {now}
            RETURNING user_id, family_id
            """,
            r => new ConsumedRefreshToken(r.GetGuid(0), r.GetGuid(1)),
            cancellationToken);
        return rows.Count == 1 ? rows[0] : null;
    }

    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.Set<RefreshToken>().AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public Task<int> RevokeFamilyAsync(Guid userId, Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Set<RefreshToken>().Where(t => t.UserId == userId && t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

    public Task RevokeAllForUserAsync(Guid userId, Guid? exceptFamilyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Set<RefreshToken>().Where(t => t.UserId == userId && t.RevokedAt == null && t.FamilyId != exceptFamilyId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

    public async Task<IReadOnlyList<SessionResponse>> ListActiveAsync(Guid userId, Guid? currentFamilyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Set<RefreshToken>().AsNoTracking()
            .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now)
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new SessionResponse(t.FamilyId, t.CreatedAt, t.ExpiresAt, t.CreatedIp, t.UserAgent, t.FamilyId == currentFamilyId))
            .ToListAsync(cancellationToken);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Set<RefreshToken>().Where(t => t.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
}
