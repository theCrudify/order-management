namespace OrderManagement.Common.Infrastructure.Persistence;

/// <summary>Makes user text safe inside a LIKE pattern, so <c>%</c> and <c>_</c> are searched literally.</summary>
public static class LikePattern
{
    public const string EscapeCharacter = "\\";

    public static string Escape(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
