namespace OrderManagement.Api.Filters;

public static class EndpointConventions
{
    /// <summary>Validates the bound argument of type <typeparamref name="T"/> (body or <c>[AsParameters]</c> query record).</summary>
    public static RouteHandlerBuilder WithValidation<T>(this RouteHandlerBuilder builder)
        where T : class
    {
        return builder.AddEndpointFilter<ValidationFilter<T>>().ProducesProblem(StatusCodes.Status400BadRequest);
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
