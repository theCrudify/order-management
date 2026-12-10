namespace OrderManagement.SharedKernel.Exceptions;

/// <summary>Someone else changed the resource first. For orders it says what the order looks like now and who changed it.</summary>
public sealed class ConcurrencyConflictException(string message) : DomainException(ErrorCodes.ConcurrencyConflict, message)
{
    public ConcurrencyConflictException(string message, string currentStatus, int currentVersion, string? lastChangedBy)
        : this(message)
    {
        CurrentStatus = currentStatus;
        CurrentVersion = currentVersion;
        LastChangedBy = lastChangedBy;
    }

    public string? CurrentStatus { get; }

    public int? CurrentVersion { get; }

    public string? LastChangedBy { get; }
}
