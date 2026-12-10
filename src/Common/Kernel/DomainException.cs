namespace OrderManagement.SharedKernel;

/// <summary>Base type for every business-rule violation. Carries the code exposed to API clients.</summary>
public abstract class DomainException(string errorCode, string message) : Exception(message)
{
    /// <summary>One of the constants in <see cref="ErrorCodes"/>.</summary>
    public string ErrorCode { get; } = errorCode;
}
