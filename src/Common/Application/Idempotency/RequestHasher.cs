using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OrderManagement.Common.Application.Idempotency;

/// <summary>
/// Fingerprint of a request, used to tell a retry (same key, same request) from a key that is being
/// reused for something else. Differences that do not change the meaning are ignored: surrounding
/// whitespace in strings and the order of list entries (the items of an order).
/// </summary>
public static class RequestHasher
{
    /// <returns>SHA-256 as 64 lowercase hex characters.</returns>
    public static string Compute<T>(string scope, T request)
    {
        var canonical = Normalize(JsonSerializer.SerializeToNode(request, JsonSerializerOptions.Web))?.ToJsonString() ?? "null";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(scope + "\n" + canonical)));
    }

    private static JsonNode? Normalize(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(p.Key, Normalize(p.Value)))),
        JsonArray a => new JsonArray([.. a.Select(Normalize).OrderBy(n => n?.ToJsonString() ?? "null", StringComparer.Ordinal)]),
        JsonValue v when v.GetValueKind() == JsonValueKind.String => JsonValue.Create(v.GetValue<string>().Trim()),
        _ => node?.DeepClone(),
    };
}
