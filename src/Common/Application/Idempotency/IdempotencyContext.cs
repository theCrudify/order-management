namespace OrderManagement.Common.Application.Idempotency;

/// <summary>
/// Which operation a key belongs to. The scope names the operation, its target and the calling user, so
/// the same key sent by someone else is a different key and can never replay another user's response.
/// </summary>
/// <param name="Scope">For example <c>orders.create:{userId}</c>.</param>
/// <param name="Key">Null when the endpoint makes the header optional and the client left it out.</param>
public sealed record IdempotencyContext(string Scope, string? Key);
