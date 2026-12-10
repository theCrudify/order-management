using OrderManagement.Common.Application.Idempotency;

namespace OrderManagement.Api.Filters;

public static class IdempotencyHttpExtensions
{
    /// <summary>The context prepared by <see cref="IdempotencyFilter"/> for this request.</summary>
    public static IdempotencyContext GetIdempotencyContext(this HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return http.Items[typeof(IdempotencyContext)] as IdempotencyContext
            ?? throw new InvalidOperationException("The endpoint must be mapped with WithIdempotency().");
    }

    /// <summary>Writes a first result and a replayed one the same way; a replay only adds a header saying so.</summary>
    public static IResult ToHttpResult<T>(this IdempotentResult<T> result, HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(http);
        var headers = http.Response.Headers;
        if (result.ETag is not null)
        {
            headers.ETag = result.ETag;
        }

        if (result.Location is not null)
        {
            headers.Location = result.Location;
        }

        if (result.IsReplay)
        {
            headers[IdempotencyKey.ReplayedHeaderName] = "true";
        }

        return TypedResults.Json(result.Body, statusCode: result.StatusCode);
    }
}
