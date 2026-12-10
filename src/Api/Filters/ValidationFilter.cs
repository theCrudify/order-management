using FluentValidation;
using OrderManagement.Api.ErrorHandling;

namespace OrderManagement.Api.Filters;

/// <summary>Runs the FluentValidation validator for the endpoint argument of type <typeparamref name="T"/> before the handler.</summary>
public sealed class ValidationFilter<T>(IValidator<T> validator) : IEndpointFilter
    where T : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        if (context.Arguments.OfType<T>().FirstOrDefault() is not { } argument)
        {
            return Problems.Result(ExceptionProblemMapper.Map(new BadHttpRequestException("Request body is required."), includeInternalDetails: false));
        }

        var result = await validator.ValidateAsync(argument, context.HttpContext.RequestAborted);
        return result.IsValid
            ? await next(context)
            : Problems.Result(ExceptionProblemMapper.Validation(ValidationErrors.ToDictionary(result.Errors)));
    }
}
