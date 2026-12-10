using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Domain;

public sealed class InvalidStatusTransitionException(Guid orderId, OrderStatus from, OrderStatus to)
    : DomainException(ErrorCodes.InvalidStatusTransition, $"Order '{orderId}' cannot change from {from} to {to}.")
{
    public OrderStatus From { get; } = from;

    public OrderStatus To { get; } = to;
}
