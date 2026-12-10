using System.Collections.Frozen;

namespace OrderManagement.Orders.Domain;

/// <summary>The only place that knows which order status changes are allowed.</summary>
public static class OrderStatusTransitions
{
    private static readonly FrozenDictionary<OrderStatus, OrderStatus[]> s_allowed = new Dictionary<OrderStatus, OrderStatus[]>
    {
        [OrderStatus.Pending] = [OrderStatus.Confirmed, OrderStatus.Cancelled],
        [OrderStatus.Confirmed] = [OrderStatus.Shipped, OrderStatus.Cancelled],
        [OrderStatus.Shipped] = [OrderStatus.Delivered],
        [OrderStatus.Delivered] = [],
        [OrderStatus.Cancelled] = [],
    }.ToFrozenDictionary();

    public static IReadOnlyDictionary<OrderStatus, OrderStatus[]> Allowed => s_allowed;

    public static bool CanTransition(OrderStatus from, OrderStatus to) => s_allowed[from].Contains(to);

    public static bool IsTerminal(OrderStatus status) => s_allowed[status].Length == 0;

    public static bool IsCancellable(OrderStatus status) => CanTransition(status, OrderStatus.Cancelled);
}
