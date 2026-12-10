using OrderManagement.Application.Abstractions;

namespace OrderManagement.Api.Middleware;

internal sealed class HttpCorrelationIdAccessor(IHttpContextAccessor httpContextAccessor) : ICorrelationIdAccessor
{
    public string? CorrelationId =>
        httpContextAccessor.HttpContext is { } context ? CorrelationIdMiddleware.Get(context) : null;
}
