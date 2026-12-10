using FluentValidation.Results;

namespace OrderManagement.Web.Services;

/// <summary>
/// Messages per form field, whether they come from the shared validators running in the browser
/// ("Items[0].Quantity") or from the server ("items[0].quantity"): the lookup ignores case.
/// </summary>
public sealed class FieldErrors
{
    private readonly Dictionary<string, string> _messages = new(StringComparer.OrdinalIgnoreCase);

    public static FieldErrors None { get; } = new();

    public bool Any => _messages.Count > 0;

    public string? this[string field] => _messages.GetValueOrDefault(field);

    public static FieldErrors From(ValidationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var errors = new FieldErrors();
        foreach (var group in result.Errors.GroupBy(e => e.PropertyName, StringComparer.OrdinalIgnoreCase))
        {
            errors._messages[group.Key] = string.Join(" ", group.Select(e => e.ErrorMessage));
        }

        return errors;
    }

    public static FieldErrors From(ApiError? error)
    {
        var errors = new FieldErrors();
        foreach (var (field, messages) in error?.Errors ?? new Dictionary<string, string[]>(StringComparer.Ordinal))
        {
            errors._messages[field] = string.Join(" ", messages);
        }

        return errors;
    }
}
