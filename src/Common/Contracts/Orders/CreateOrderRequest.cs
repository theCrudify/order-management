namespace OrderManagement.Contracts.Orders;

/// <summary>The request body exactly as the brief defines it: customerId, items and shippingAddress.</summary>
public sealed record CreateOrderRequest(Guid CustomerId, IReadOnlyList<CreateOrderItemRequest> Items, string ShippingAddress);
