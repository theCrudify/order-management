using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OrderManagement.Web.Tests;

/// <summary>Stands in for the server: answers by method and path, and remembers every request it saw.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, Func<RecordedRequest, Task<HttpResponseMessage>>> _routes = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();

    public IReadOnlyList<RecordedRequest> Requests => [.. _requests];

    public static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body, options: JsonSerializerOptions.Web) };

    public static HttpResponseMessage Problem(int status, string code, string detail = "Detail from the server.", object? meta = null, object? errors = null) =>
        new((HttpStatusCode)status)
        {
            Content = JsonContent.Create(
                new { title = "Server title", status, detail, code, correlationId = "corr-123", meta, errors },
                new System.Net.Http.Headers.MediaTypeHeaderValue("application/problem+json"),
                JsonSerializerOptions.Web),
        };

    public IReadOnlyList<RecordedRequest> Sent(HttpMethod method, string path) =>
        [.. _requests.Where(r => r.Method == method && string.Equals(r.Path, path, StringComparison.Ordinal))];

    public void On(HttpMethod method, string path, Func<RecordedRequest, HttpResponseMessage> respond) =>
        On(method, path, request => Task.FromResult(respond(request)));

    /// <summary>A later registration for the same method and path replaces the earlier one.</summary>
    public void On(HttpMethod method, string path, Func<RecordedRequest, Task<HttpResponseMessage>> respond)
    {
        ArgumentNullException.ThrowIfNull(method);
        _routes[$"{method} {path}"] = respond;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var recorded = new RecordedRequest(
            request.Method,
            request.RequestUri!.AbsolutePath,
            request.RequestUri.Query,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken),
            Header(request, "Idempotency-Key"),
            Header(request, "If-Match"),
            request.Headers.Authorization?.ToString());
        _requests.Enqueue(recorded);
        return _routes.TryGetValue($"{request.Method} {recorded.Path}", out var respond)
            ? await respond(recorded)
            : Problem(404, "NOT_FOUND");
    }

    private static string? Header(HttpRequestMessage request, string name) =>
        request.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
}
