using OrderManagement.Contracts.Auth;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Application.Auth.Tokens;

public interface IRefreshTokenRepository
{
    void Add(RefreshToken token);

    /// <summary>Marks the token used if, and only if, it is still usable. Exactly one concurrent caller gets a result.</summary>
    Task<ConsumedRefreshToken?> TryConsumeAsync(string tokenHash, Guid replacedById, DateTimeOffset now, CancellationToken cancellationToken);

    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task<int> RevokeFamilyAsync(Guid userId, Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    Task RevokeAllForUserAsync(Guid userId, Guid? exceptFamilyId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionResponse>> ListActiveAsync(Guid userId, Guid? currentFamilyId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
