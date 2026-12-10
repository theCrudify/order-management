namespace OrderManagement.Common.Application.Idempotency;

/// <summary>What an operation produced, in the form needed to answer the same way again later.</summary>
public sealed record OperationResult<T>(int StatusCode, T Body, Guid? ResourceId, string? Location, string? ETag);
