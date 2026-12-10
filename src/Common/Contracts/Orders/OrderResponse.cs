namespace OrderManagement.Contracts.Orders;

public sealed record OrderResponse(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    string Status,
    string ShippingAddress,
    IReadOnlyList<OrderItemResponse> Items,
    decimal TotalAmount,
    int Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CancelledAt,
    string? CancelReason,
    IReadOnlyList<string> AllowedTransitions);
