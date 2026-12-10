using System.Text.Json;
using FluentValidation.Results;

namespace OrderManagement.Api.ErrorHandling;

public static class ValidationErrors
{
    /// <summary>Groups failures by field, with the path written the way the JSON body spells it (<c>items[0].quantity</c>).</summary>
    public static IReadOnlyDictionary<string, string[]> ToDictionary(IEnumerable<ValidationFailure> failures)
    {
        return failures
            .GroupBy(f => ToCamelCasePath(f.PropertyName), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
    }

    private static string ToCamelCasePath(string propertyPath) =>
        string.Join('.', propertyPath.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
