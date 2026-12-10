namespace OrderManagement.SharedKernel.Exceptions;

/// <summary>A rule without a dedicated exception type was violated. Maps to 422.</summary>
public sealed class BusinessRuleException(string errorCode, string message) : DomainException(errorCode, message);
