using OrderManagement.SharedKernel;

namespace OrderManagement.Identity.Domain;

public sealed class AccountLockedException(TimeSpan retryAfter)
    : DomainException(ErrorCodes.AccountLocked, "Too many failed sign-in attempts. Try again later.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
