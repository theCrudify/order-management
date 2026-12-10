namespace OrderManagement.Web.Tests;

public sealed record RecordedRequest(HttpMethod Method, string Path, string Query, string? Body, string? IdempotencyKey, string? IfMatch, string? Authorization);
