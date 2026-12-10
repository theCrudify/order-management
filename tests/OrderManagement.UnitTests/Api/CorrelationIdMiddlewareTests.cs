using Microsoft.AspNetCore.Http;
using OrderManagement.Api.Middleware;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Api;

public sealed class CorrelationIdMiddlewareTests
{
    [Theory]
    [InlineData("abc-123")]
    [InlineData("0f8c1c2e_4.5")]
    public async Task ValidHeader_IsReused(string supplied)
    {
        var (context, seenByNext) = await InvokeAsync(supplied);

        seenByNext.ShouldBe(supplied);
        context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString().ShouldBe(supplied);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("new\nline")]
    [InlineData("<script>")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 65 characters
    public async Task InvalidHeader_IsReplaced(string supplied)
    {
        var (context, seenByNext) = await InvokeAsync(supplied);

        Guid.TryParseExact(seenByNext, "N", out _).ShouldBeTrue();
        context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString().ShouldBe(seenByNext);
    }

    [Fact]
    public async Task MissingHeader_GeneratesId()
    {
        var (context, seenByNext) = await InvokeAsync(supplied: null);

        Guid.TryParseExact(seenByNext, "N", out _).ShouldBeTrue();
        context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString().ShouldBe(seenByNext);
    }

    private static async Task<(HttpContext Context, string? SeenByNext)> InvokeAsync(string? supplied)
    {
        var context = new DefaultHttpContext();
        if (supplied is not null)
        {
            context.Request.Headers[CorrelationIdMiddleware.HeaderName] = supplied;
        }

        string? seen = null;
        var middleware = new CorrelationIdMiddleware(ctx =>
        {
            seen = CorrelationIdMiddleware.Get(ctx);
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);
        return (context, seen);
    }
}
