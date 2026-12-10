
using OrderManagement.Api.OpenApi;

namespace OrderManagement.Api.Filters;

public static class EndpointConventions
{
    /// <summary>Validates the bound argument of type <typeparamref name="T"/> (body or <c>[AsParameters]</c> query record).</summary>
    public static RouteHandlerBuilder WithValidation<T>(this RouteHandlerBuilder builder)
        where T : class
    {
        return builder.AddEndpointFilter<ValidationFilter<T>>().ProducesProblem(StatusCodes.Status400BadRequest);
    }

    /// <summary>Like <see cref="WithValidation{T}"/>, for endpoints whose body may be left out entirely.</summary>
    public static RouteHandlerBuilder WithOptionalValidation<T>(this RouteHandlerBuilder builder)
        where T : class
    {
        return builder
            .AddEndpointFilter((context, next) => ValidationFilter<T>.ValidateAsync(
                context, next, context.HttpContext.RequestServices.GetRequiredService<FluentValidation.IValidator<T>>(), bodyIsOptional: true))
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    /// <summary>
    /// Makes the endpoint idempotent per <c>Idempotency-Key</c>. Add it after authorization and validation.
    /// </summary>
    public static RouteHandlerBuilder WithIdempotency(this RouteHandlerBuilder builder, string scopeTemplate, bool required) =>
        builder.AddEndpointFilter(new IdempotencyFilter(scopeTemplate, required)).WithMetadata(new IdempotencyKeyHeaderMetadata(required));

    /// <summary>Stock and order state must always be current: nothing between client and API may cache them.</summary>
    public static RouteGroupBuilder WithNoStore(this RouteGroupBuilder group)
    {
        return group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
    }

    /// <summary>Documents the errors any endpoint can return.</summary>
    public static TBuilder WithStandardProblems<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status500InternalServerError);
    }
}
