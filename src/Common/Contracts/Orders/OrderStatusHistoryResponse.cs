namespace OrderManagement.Contracts.Orders;

public sealed record OrderStatusHistoryResponse(string? FromStatus, string ToStatus, string ChangedBy, string? Reason, DateTimeOffset ChangedAt);
