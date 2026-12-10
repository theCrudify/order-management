using System.Net.Http.Json;
using System.Text.Json;

namespace OrderManagement.Web.Services;

/// <summary>An error answer of the API: the shared problem format, including the ID to trace it in the logs.</summary>
public sealed record ApiError(
    int Status, string Code, string Title, string Detail, IReadOnlyDictionary<string, string[]> Errors, string? CorrelationId, JsonElement? Meta)
{
    public const string NetworkCode = "NETWORK_ERROR";

    private static readonly IReadOnlyDictionary<string, string[]> s_noErrors = new Dictionary<string, string[]>(StringComparer.Ordinal);

    public static ApiError Network { get; } = new(
        0, NetworkCode, "Tidak dapat menghubungi server", "Periksa koneksi Anda, lalu coba lagi.", s_noErrors, CorrelationId: null, Meta: null);

    /// <summary>A value from <c>meta</c> as text, or null when it is not there.</summary>
    public string? MetaText(string name) =>
        Meta is { ValueKind: JsonValueKind.Object } meta && meta.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(v => v.ToString())),
                JsonValueKind.Null => null,
                _ => value.ToString(),
            }
            : null;

    public static async Task<ApiError> ReadAsync(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var status = (int)response.StatusCode;
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            string Text(string name) => problem.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
            var errors = problem.TryGetProperty("errors", out var list) && list.ValueKind == JsonValueKind.Object
                ? list.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(m => m.ToString()).ToArray(), StringComparer.Ordinal)
                : s_noErrors;
            return new ApiError(
                status, Text("code"), Text("title"), Text("detail"), errors, Text("correlationId"),
                problem.TryGetProperty("meta", out var meta) ? meta.Clone() : null);
        }
        catch (JsonException)
        {
            // Not from this API (a proxy error page, for instance).
            return new ApiError(status, "HTTP_" + status, "Permintaan gagal", $"Server menjawab dengan status {status}.", s_noErrors, CorrelationId: null, Meta: null);
        }
    }
}
