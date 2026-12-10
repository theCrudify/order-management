namespace OrderManagement.Contracts.Orders;

public sealed record OrderListItemResponse(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    string Status,
    int ItemCount,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
