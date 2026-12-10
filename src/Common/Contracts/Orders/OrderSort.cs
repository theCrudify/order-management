namespace OrderManagement.Contracts.Orders;

public static class OrderSort
{
    public const string CreatedAt = "createdAt";
    public const string TotalAmount = "totalAmount";
    public const string OrderNumber = "orderNumber";

    public static IReadOnlyList<string> Fields { get; } = [CreatedAt, TotalAmount, OrderNumber];

    public static IReadOnlyList<string> Directions { get; } = ["asc", "desc"];
}
