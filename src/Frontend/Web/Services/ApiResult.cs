namespace OrderManagement.Web.Services;

/// <param name="Value">The response body; default when the request failed or the answer has no body.</param>
/// <param name="Error">Null when the request succeeded.</param>
/// <param name="Replayed">True when the server recognised a retry and returned the earlier result.</param>
public sealed record ApiResult<T>(T? Value, ApiError? Error, bool Replayed)
{
    public bool Ok => Error is null;
}
