namespace OrderManagement.SharedKernel.Exceptions;

public sealed class IdempotencyKeyReusedException(string key)
    : DomainException(ErrorCodes.IdempotencyKeyReused, $"Idempotency key '{key}' was already used with a different request body.");
