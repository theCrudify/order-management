namespace OrderManagement.Contracts.Orders;

/// <summary>The status values of the brief, as they appear in requests and responses.</summary>
public static class OrderStatuses
{
    public const string Pending = "Pending";
    public const string Confirmed = "Confirmed";
    public const string Shipped = "Shipped";
    public const string Delivered = "Delivered";
    public const string Cancelled = "Cancelled";

    public static IReadOnlyList<string> All { get; } = [Pending, Confirmed, Shipped, Delivered, Cancelled];

    public static bool IsKnown(string? status) => All.Contains(status, StringComparer.OrdinalIgnoreCase);
}
