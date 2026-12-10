namespace OrderManagement.SharedKernel;

/// <summary>
/// Machine-readable error codes returned in the <c>code</c> field of every error response.
/// Single source of truth: Domain exceptions, API responses and the frontend all read these constants.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string MalformedRequest = "MALFORMED_REQUEST";
    public const string IdempotencyKeyRequired = "IDEMPOTENCY_KEY_REQUIRED";
    public const string IdempotencyKeyInvalid = "IDEMPOTENCY_KEY_INVALID";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
    public const string OrderNotFound = "ORDER_NOT_FOUND";
    public const string ProductNotFound = "PRODUCT_NOT_FOUND";
    public const string ConcurrencyConflict = "CONCURRENCY_CONFLICT";
    public const string DuplicateResource = "DUPLICATE_RESOURCE";
    public const string InsufficientStock = "INSUFFICIENT_STOCK";
    public const string InvalidStatusTransition = "INVALID_STATUS_TRANSITION";
    public const string OrderNotCancellable = "ORDER_NOT_CANCELLABLE";
    public const string UnknownCustomer = "UNKNOWN_CUSTOMER";
    public const string InternalError = "INTERNAL_ERROR";
}
