using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using OrderManagement.Api.Filters;
using OrderManagement.SharedKernel;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Api;

public sealed class ValidationFilterTests
{
    private readonly ValidationFilter<Sample> _filter = new(new SampleValidator());

    [Fact]
    public async Task Invalid_Returns400WithErrorsAndSkipsHandler()
    {
        var handlerCalled = false;

        var result = await _filter.InvokeAsync(Context(new Sample(Quantity: 0)), _ =>
        {
            handlerCalled = true;
            return ValueTask.FromResult<object?>(null);
        });

        handlerCalled.ShouldBeFalse();
        var problem = result.ShouldBeOfType<ProblemHttpResult>();
        problem.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        problem.ProblemDetails.Extensions["code"].ShouldBe(ErrorCodes.ValidationFailed);
        var errors = problem.ProblemDetails.Extensions["errors"].ShouldBeAssignableTo<IReadOnlyDictionary<string, string[]>>().ShouldNotBeNull();
        errors.ShouldContainKey("quantity");
    }

    [Fact]
    public async Task Valid_CallsHandler()
    {
        var result = await _filter.InvokeAsync(Context(new Sample(Quantity: 1)), _ => ValueTask.FromResult<object?>("handled"));

        result.ShouldBe("handled");
    }

    [Fact]
    public async Task MissingArgument_Returns400()
    {
        var context = EndpointFilterInvocationContext.Create(new DefaultHttpContext(), "not a sample");

        var result = await _filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>("handled"));

        result.ShouldBeOfType<ProblemHttpResult>().StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
    }

    private static EndpointFilterInvocationContext Context(Sample sample) =>
        EndpointFilterInvocationContext.Create(new DefaultHttpContext(), sample);

    private sealed record Sample(int Quantity);

    private sealed class SampleValidator : AbstractValidator<Sample>
    {
        public SampleValidator() => RuleFor(s => s.Quantity).GreaterThan(0);
    }
}
