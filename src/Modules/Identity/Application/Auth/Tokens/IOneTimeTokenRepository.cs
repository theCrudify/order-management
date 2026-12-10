using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Application.Auth.Tokens;

public interface IOneTimeTokenRepository
{
    void Add(OneTimeToken token);

    /// <summary>Marks the token used atomically and returns its owner, or null when it is unknown, used or expired.</summary>
    Task<Guid?> TryConsumeAsync(string tokenHash, OneTimeTokenPurpose purpose, DateTimeOffset now, CancellationToken cancellationToken);

    Task InvalidateAsync(Guid userId, OneTimeTokenPurpose purpose, DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
