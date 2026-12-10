using System.Net;
using System.Text.Json;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.Middleware;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Api;

[Collection(ApiTests.Name)]
public sealed class ErrorFormatTests(IntegrationApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("validation", 400, ErrorCodes.ValidationFailed)]
    [InlineData("malformed", 400, ErrorCodes.MalformedRequest)]
    [InlineData("order-not-found", 404, ErrorCodes.OrderNotFound)]
    [InlineData("conflict", 409, ErrorCodes.ConcurrencyConflict)]
    [InlineData("ef-conflict", 409, ErrorCodes.ConcurrencyConflict)]
    [InlineData("duplicate", 409, ErrorCodes.DuplicateResource)]
    [InlineData("insufficient-stock", 422, ErrorCodes.InsufficientStock)]
    [InlineData("invalid-transition", 422, ErrorCodes.InvalidStatusTransition)]
    [InlineData("not-cancellable", 422, ErrorCodes.OrderNotCancellable)]
    [InlineData("key-reused", 422, ErrorCodes.IdempotencyKeyReused)]
    [InlineData("unexpected", 500, ErrorCodes.InternalError)]
    public async Task EveryError_HasTheSameShape(string kind, int expectedStatus, string expectedCode)
    {
        using var client = await factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await client.GetAsync(new Uri(ThrowingStartupFilter.Prefix + kind, UriKind.Relative), Ct);

        var body = await AssertProblemAsync(response, expectedStatus, expectedCode);
        body.GetProperty("instance").GetString().ShouldBe(ThrowingStartupFilter.Prefix + kind);
    }

    [Fact]
    public async Task ValidationError_ListsFieldsUnderErrors()
    {
        using var client = await factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await client.GetAsync(new Uri(ThrowingStartupFilter.Prefix + "validation", UriKind.Relative), Ct);

        var body = await AssertProblemAsync(response, 400, ErrorCodes.ValidationFailed);
        body.GetProperty("errors").GetProperty("items[0].quantity")[0].GetString().ShouldBe("Quantity must be greater than 0.");
    }

    [Fact]
    public async Task BusinessError_CarriesMeta()
    {
        using var client = await factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await client.GetAsync(new Uri(ThrowingStartupFilter.Prefix + "insufficient-stock", UriKind.Relative), Ct);

        var meta = (await AssertProblemAsync(response, 422, ErrorCodes.InsufficientStock)).GetProperty("meta");
        meta.GetProperty("requested").GetInt32().ShouldBe(10);
        meta.GetProperty("available").GetInt32().ShouldBe(5);
    }

    [Fact]
    public async Task UnexpectedError_DoesNotLeakInternals()
    {
        using var client = await factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await client.GetAsync(new Uri(ThrowingStartupFilter.Prefix + "unexpected", UriKind.Relative), Ct);

        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain("secret internal detail");
    }

    [Fact]
    public async Task UnknownRoute_Returns404Problem()
    {
        using var client = await factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await client.GetAsync(new Uri("/no-such-route", UriKind.Relative), Ct);

        await AssertProblemAsync(response, 404, HttpErrorCodes.NotFound);
    }

    [Fact]
    public async Task WrongMethod_Returns405Problem()
    {
        using var client = await factory.CreateClientAsAsync(TestUsers.Admin1);

        using var response = await client.DeleteAsync(new Uri("/health/live", UriKind.Relative), Ct);

        await AssertProblemAsync(response, 405, HttpErrorCodes.MethodNotAllowed);
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, int expectedStatus, string expectedCode)
    {
        response.StatusCode.ShouldBe((HttpStatusCode)expectedStatus);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var body = document.RootElement.Clone();
        body.GetProperty("type").GetString().ShouldBe($"https://httpstatuses.io/{expectedStatus}");
        body.GetProperty("title").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("status").GetInt32().ShouldBe(expectedStatus);
        body.GetProperty("code").GetString().ShouldBe(expectedCode);
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("correlationId").GetString()
            .ShouldBe(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single());
        return body;
    }
}
