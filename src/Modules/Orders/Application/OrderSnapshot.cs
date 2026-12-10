using OrderManagement.Orders.Domain;

namespace OrderManagement.Orders.Application;

public sealed record OrderSnapshot(string DisplayNumber, OrderStatus Status, int Version, string? LastChangedBy);
