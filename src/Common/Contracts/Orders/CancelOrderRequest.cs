namespace OrderManagement.Contracts.Orders;

/// <summary>Cancelling needs no body at all; a reason may be given.</summary>
public sealed record CancelOrderRequest(string? Reason = null);
