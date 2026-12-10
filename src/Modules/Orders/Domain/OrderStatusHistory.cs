using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Domain;

public sealed class OrderStatusHistory
{
    private OrderStatusHistory()
    {
    }

    internal OrderStatusHistory(Guid orderId, OrderStatus? fromStatus, OrderStatus toStatus, ActorRef actor, string? reason, DateTimeOffset changedAt)
    {
        OrderId = orderId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        ChangedByUserId = actor.UserId;
        ChangedBy = actor.Name;
        Reason = reason;
        ChangedAt = changedAt;
    }

    public long Id { get; private set; }

    public Guid OrderId { get; private set; }

    public OrderStatus? FromStatus { get; private set; }

    public OrderStatus ToStatus { get; private set; }

    public Guid? ChangedByUserId { get; private set; }

    /// <summary>Snapshot of the actor's name, or "system".</summary>
    public string ChangedBy { get; private set; } = string.Empty;

    public string? Reason { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }
}
