using OrderManagement.SharedKernel;

namespace OrderManagement.Identity.Domain;

/// <summary>The caller could not be identified (bad credentials or token). Maps to 401.</summary>
public sealed class AuthenticationFailedException(string errorCode, string message) : DomainException(errorCode, message);
