namespace OrderManagement.SharedKernel.Exceptions;

public sealed class DuplicateResourceException(string message)
    : DomainException(ErrorCodes.DuplicateResource, message);
