namespace OrderManagement.Contracts.Orders;

/// <summary>The brief's body is just <c>{ "status": "Shipped" }</c>; the reason is an optional extra.</summary>
public sealed record UpdateOrderStatusRequest(string Status, string? Reason = null);
