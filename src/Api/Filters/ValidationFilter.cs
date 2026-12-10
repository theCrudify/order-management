using FluentValidation;
using OrderManagement.Api.ErrorHandling;

namespace OrderManagement.Api.Filters;

/// <summary>Runs the FluentValidation validator for the endpoint argument of type <typeparamref name="T"/> before the handler.</summary>
public sealed class ValidationFilter<T>(IValidator<T> validator) : IEndpointFilter
    where T : class
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        ValidateAsync(context, next, validator, bodyIsOptional: false);

    /// <summary>With <paramref name="bodyIsOptional"/> a request without a body passes; a body that is sent is still validated.</summary>
    internal static async ValueTask<object?> ValidateAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next, IValidator<T> validator, bool bodyIsOptional)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        if (context.Arguments.OfType<T>().FirstOrDefault() is not { } argument)
        {
            return bodyIsOptional
                ? await next(context)
                : Problems.Result(ExceptionProblemMapper.Map(new BadHttpRequestException("Request body is required."), includeInternalDetails: false));
        }

        var result = await validator.ValidateAsync(argument, context.HttpContext.RequestAborted);
        return result.IsValid
            ? await next(context)
            : Problems.Result(ExceptionProblemMapper.Validation(ValidationErrors.ToDictionary(result.Errors)));
    }
}
