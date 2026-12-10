using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderManagement.Domain.Exceptions;
using OrderManagement.Orders.Domain;
using OrderManagement.Products.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Exceptions;

namespace OrderManagement.IntegrationTests.Api;

/// <summary>
/// Adds <c>/_test/throw/{kind}</c> behind the application's own pipeline. The route exists only in tests;
/// the exception travels through the real correlation, logging and error-handling middleware.
/// </summary>
internal sealed class ThrowingStartupFilter : IStartupFilter
{
    public const string Prefix = "/_test/throw/";

    public static readonly IReadOnlyDictionary<string, Func<Exception>> Exceptions = new Dictionary<string, Func<Exception>>(StringComparer.Ordinal)
    {
        ["validation"] = () => new ValidationException([new ValidationFailure("Items[0].Quantity", "Quantity must be greater than 0.")]),
        ["malformed"] = () => new BadHttpRequestException("unreadable"),
        ["order-not-found"] = () => new NotFoundException(ErrorCodes.OrderNotFound, "Order", Guid.NewGuid()),
        ["conflict"] = () => new ConcurrencyConflictException("The order was changed by another request."),
        ["ef-conflict"] = () => new DbUpdateConcurrencyException("stale"),
        ["duplicate"] = () => new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation),
        ["insufficient-stock"] = () => new InsufficientStockException(Guid.NewGuid(), 10, 5),
        ["invalid-transition"] = () => new InvalidStatusTransitionException(Guid.NewGuid(), OrderStatus.Delivered, OrderStatus.Pending),
        ["not-cancellable"] = () => new OrderNotCancellableException(Guid.NewGuid(), OrderStatus.Shipped),
        ["key-reused"] = () => new IdempotencyKeyReusedException("key-1"),
        ["unexpected"] = () => new InvalidOperationException("secret internal detail"),
    };

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        next(app);
        app.Use((context, nextMiddleware) =>
        {
            var path = context.Request.Path.Value ?? string.Empty;
            return path.StartsWith(Prefix, StringComparison.Ordinal) && Exceptions.TryGetValue(path[Prefix.Length..], out var create)
                ? throw create()
                : nextMiddleware(context);
        });
    };
}
