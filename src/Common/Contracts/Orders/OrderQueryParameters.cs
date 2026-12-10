namespace OrderManagement.Contracts.Orders;

/// <summary>
/// Filters from the brief: status, customerId and a date range, plus paging. Sorting is an optional extra.
/// <para>
/// <c>fromDate</c> and <c>toDate</c> are both inclusive and compare against the order's creation time. A
/// <c>toDate</c> without a time of day (midnight) covers that whole day, so
/// <c>fromDate=2026-01-01&amp;toDate=2026-01-31</c> returns all of January. Send ISO 8601 values with an
/// offset; without one the server's time zone is assumed.
/// </para>
/// </summary>
public sealed record OrderQueryParameters(
    string? Status = null,
    Guid? CustomerId = null,
    DateTimeOffset? FromDate = null,
    DateTimeOffset? ToDate = null,
    int? Page = null,
    int? PageSize = null,
    string? SortBy = null,
    string? SortDir = null);
