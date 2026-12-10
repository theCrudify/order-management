using System.Globalization;
using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Domain;

public sealed class Order
{
    public const int ShippingAddressMaxLength = 500;

    private readonly List<OrderItem> _items = [];
    private readonly List<OrderStatusHistory> _statusHistory = [];

    private Order()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Assigned by a database identity column, so concurrent creates can never collide.</summary>
    public long OrderNumber { get; private set; }

    public Guid CustomerId { get; private set; }

    public OrderStatus Status { get; private set; }

    public string ShippingAddress { get; private set; } = string.Empty;

    public decimal TotalAmount { get; private set; }

    /// <summary>Optimistic concurrency token, incremented on every change.</summary>
    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public string? CancelReason { get; private set; }

    public IReadOnlyList<OrderItem> Items => _items;

    public IReadOnlyList<OrderStatusHistory> StatusHistory => _statusHistory;

    public string DisplayNumber => string.Create(CultureInfo.InvariantCulture, $"ORD-{OrderNumber:D6}");

    public static Order Create(Guid customerId, string shippingAddress, IReadOnlyCollection<OrderItem> items, ActorRef actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(actor);
        if (items.Count == 0)
        {
            throw new ArgumentException("An order needs at least one item.", nameof(items));
        }

        if (items.DistinctBy(i => i.ProductId).Count() != items.Count)
        {
            throw new ArgumentException("Items for the same product must be merged before creating an order.", nameof(items));
        }

        var order = new Order
        {
            Id = Guid.CreateVersion7(now),
            CustomerId = Guard.NotEmpty(customerId),
            Status = OrderStatus.Pending,
            ShippingAddress = Guard.MaxLength(Guard.NotEmpty(shippingAddress), ShippingAddressMaxLength, nameof(shippingAddress)),
            TotalAmount = items.Sum(i => i.LineTotal),
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };

        foreach (var item in items)
        {
            item.OrderId = order.Id;
            order._items.Add(item);
        }

        order._statusHistory.Add(new OrderStatusHistory(order.Id, fromStatus: null, OrderStatus.Pending, actor, reason: null, now));
        return order;
    }

    public void ChangeStatus(OrderStatus to, ActorRef actor, string? reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (to == OrderStatus.Cancelled && !OrderStatusTransitions.IsCancellable(Status))
        {
            throw new OrderNotCancellableException(Id, Status);
        }

        if (!OrderStatusTransitions.CanTransition(Status, to))
        {
            throw new InvalidStatusTransitionException(Id, Status, to);
        }

        _statusHistory.Add(new OrderStatusHistory(Id, Status, to, actor, reason, now));
        Status = to;
        UpdatedAt = now;
        Version++;
        if (to == OrderStatus.Cancelled)
        {
            CancelledAt = now;
            CancelReason = reason;
        }
    }
}
