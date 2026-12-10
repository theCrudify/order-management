namespace OrderManagement.Api.ErrorHandling;

/// <summary>Everything that varies between error responses; the rest of the body is added uniformly.</summary>
public sealed record ProblemDescriptor(
    int Status,
    string Code,
    string Title,
    string Detail,
    IReadOnlyDictionary<string, object?>? Meta = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    TimeSpan? RetryAfter = null);
