namespace OrderManagement.Api.OpenApi;

/// <summary>Endpoint metadata: the operation reads the <c>Idempotency-Key</c> header.</summary>
public sealed record IdempotencyKeyHeaderMetadata(bool Required);
