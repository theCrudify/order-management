using System.Text.RegularExpressions;
using OrderManagement.SharedKernel;

namespace OrderManagement.Api.Filters;

/// <summary>Rules for the <c>Idempotency-Key</c> header: 1 to 100 characters of letters, digits and <c>- _ : .</c></summary>
public static partial class IdempotencyKey
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeaderName = "Idempotent-Replayed";

    /// <returns>False with an error code when the header is missing but required, or is not a valid key.</returns>
    public static bool TryParse(string? header, bool required, out string? key, out string? errorCode)
    {
        key = null;
        errorCode = null;
        if (string.IsNullOrWhiteSpace(header))
        {
            errorCode = required ? ErrorCodes.IdempotencyKeyRequired : null;
            return !required;
        }

        if (!Format().IsMatch(header))
        {
            errorCode = ErrorCodes.IdempotencyKeyInvalid;
            return false;
        }

        key = header;
        return true;
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-_:.]{1,100}\z", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Format();
}
