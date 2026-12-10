using OrderManagement.Api.ErrorHandling;
using OrderManagement.Common.Application.Idempotency;
using OrderManagement.Common.Application.Security;
using OrderManagement.SharedKernel;

namespace OrderManagement.Api.Filters;

/// <summary>
/// Reads and checks the <c>Idempotency-Key</c> header and works out the scope it applies to. It runs after
/// authorization and validation, so a request that is not allowed or not valid never records a key.
/// </summary>
/// <param name="scopeTemplate">Operation name; <c>{id}</c> is replaced by the route value. The user id is appended.</param>
/// <param name="required">Whether a request without the header is rejected.</param>
public sealed class IdempotencyFilter(string scopeTemplate, bool required) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        if (!IdempotencyKey.TryParse(http.Request.Headers[IdempotencyKey.HeaderName], required, out var key, out var errorCode))
        {
            return Problems.Result(string.Equals(errorCode, ErrorCodes.IdempotencyKeyRequired, StringComparison.Ordinal)
                ? new ProblemDescriptor(
                    StatusCodes.Status400BadRequest, errorCode!, "Idempotency key required",
                    $"Send an {IdempotencyKey.HeaderName} header with a unique value (a UUID is recommended) so a retry cannot repeat the action.")
                : new ProblemDescriptor(
                    StatusCodes.Status400BadRequest, errorCode!, "Idempotency key invalid",
                    $"{IdempotencyKey.HeaderName} must be 1 to 100 characters: letters, digits and - _ : . only."));
        }

        var userId = http.RequestServices.GetRequiredService<ICurrentUser>().Id;
        var scope = scopeTemplate.Replace("{id}", http.GetRouteValue("id")?.ToString(), StringComparison.Ordinal);
        http.Items[typeof(IdempotencyContext)] = new IdempotencyContext($"{scope}:{userId}", key);
        return await next(context);
    }
}
