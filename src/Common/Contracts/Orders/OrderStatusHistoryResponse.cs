namespace OrderManagement.Contracts.Orders;

public sealed record OrderStatusHistoryResponse(string? FromStatus, string ToStatus, Guid? ChangedByUserId, string ChangedBy, string? Reason, DateTimeOffset ChangedAt);
