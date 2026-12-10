using OrderManagement.Contracts.Orders;
using OrderManagement.Orders.Domain;

namespace OrderManagement.Orders.Application;

internal static class OrderMappings
{
    public static OrderResponse ToResponse(this Order order) => new(
        order.Id,
        order.DisplayNumber,
        order.CustomerId,
        order.Status.ToString(),
        order.ShippingAddress,
        [.. order.Items.OrderBy(i => i.ProductName, StringComparer.Ordinal).Select(i => new OrderItemResponse(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.LineTotal))],
        order.TotalAmount,
        order.Version,
        order.CreatedAt,
        order.UpdatedAt,
        order.CancelledAt,
        order.CancelReason);

    public static OrderStatusHistoryResponse ToResponse(this OrderStatusHistory entry) =>
        new(entry.FromStatus?.ToString(), entry.ToStatus.ToString(), entry.ChangedBy, entry.Reason, entry.ChangedAt);
}
