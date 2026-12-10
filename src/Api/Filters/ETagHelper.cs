using System.Globalization;

namespace OrderManagement.Api.Filters;

/// <summary>Orders expose their version as an ETag; clients may send it back in If-Match to guard an update.</summary>
public static class ETagHelper
{
    public static string Format(int version) => $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    /// <summary>Accepts <c>"3"</c> and the weak form <c>W/"3"</c>. A missing header is fine and yields null.</summary>
    /// <returns>False when the header is present but is not a version.</returns>
    public static bool TryParseVersion(string? header, out int? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(header))
        {
            return true;
        }

        var value = header.AsSpan().Trim();
        if (value.StartsWith("W/", StringComparison.Ordinal))
        {
            value = value[2..];
        }

        if (value.Length < 3 || value[0] != '"' || value[^1] != '"'
            || !int.TryParse(value[1..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed < 1)
        {
            return false;
        }

        version = parsed;
        return true;
    }
}
