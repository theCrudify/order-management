namespace OrderManagement.Common.Application.Idempotency;

public sealed record IdempotentResult<T>(int StatusCode, T Body, string? Location, string? ETag, bool IsReplay);
