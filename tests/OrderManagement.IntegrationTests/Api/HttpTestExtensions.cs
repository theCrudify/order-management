using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OrderManagement.Api.Middleware;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Api;

internal static class HttpTestExtensions
{
    /// <summary>Pass as the key to send a request without the header.</summary>
    public const string NoIdempotencyKey = "";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<HttpResponseMessage> SendAsync(this HttpClient client, HttpMethod method, string path, object? body = null, string? bearer = null, string? cookie = null, string? ifMatch = null, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        // A POST gets a fresh key unless the test chooses one (or chooses to send none).
        idempotencyKey ??= method == HttpMethod.Post ? Guid.NewGuid().ToString() : NoIdempotencyKey;
        if (idempotencyKey.Length > 0)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(request, Ct);
    }

    public static Task<HttpResponseMessage> PatchApiAsync(this HttpClient client, string path, object body, string? ifMatch = null, string? idempotencyKey = null) =>
        client.SendAsync(HttpMethod.Patch, path, body, ifMatch: ifMatch, idempotencyKey: idempotencyKey);

    public static Task<HttpResponseMessage> PostApiAsync(this HttpClient client, string path, object? body = null, string? bearer = null, string? idempotencyKey = null) =>
        client.SendAsync(HttpMethod.Post, path, body, bearer, idempotencyKey: idempotencyKey);

    public static Task<HttpResponseMessage> PutApiAsync(this HttpClient client, string path, object body) => client.SendAsync(HttpMethod.Put, path, body);

    public static Task<HttpResponseMessage> GetApiAsync(this HttpClient client, string path, string? bearer = null) =>
        client.SendAsync(HttpMethod.Get, path, bearer: bearer);

    public static Task<HttpResponseMessage> DeleteApiAsync(this HttpClient client, string path) => client.SendAsync(HttpMethod.Delete, path);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(expected, text);
        return JsonSerializer.Deserialize<T>(text, JsonSerializerOptions.Web)!;
    }

    public static async Task ShouldBeAsync(this Task<HttpResponseMessage> pending, HttpStatusCode expected)
    {
        using var response = await pending;
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Asserts the shared error shape and returns the body for further checks.</summary>
    public static async Task<JsonElement> ShouldBeProblemAsync(this Task<HttpResponseMessage> pending, HttpStatusCode status, string code)
    {
        using var response = await pending;
        return await response.ShouldBeProblemAsync(status, code);
    }

    public static async Task<JsonElement> ShouldBeProblemAsync(this HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(status, text);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        using var document = JsonDocument.Parse(text);
        var body = document.RootElement.Clone();
        body.GetProperty("code").GetString().ShouldBe(code);
        body.GetProperty("status").GetInt32().ShouldBe((int)status);
        body.GetProperty("correlationId").GetString().ShouldBe(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single());
        return body;
    }
}
