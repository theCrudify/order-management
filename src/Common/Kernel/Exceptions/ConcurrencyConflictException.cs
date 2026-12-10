using OrderManagement.SharedKernel;

namespace OrderManagement.Domain.Exceptions;

public sealed class ConcurrencyConflictException(string message)
    : DomainException(ErrorCodes.ConcurrencyConflict, message);
