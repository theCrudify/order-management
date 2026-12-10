using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Domain;

public sealed class OrderNotCancellableException(Guid orderId, OrderStatus status)
    : DomainException(ErrorCodes.OrderNotCancellable, $"Order '{orderId}' is {status} and can only be cancelled while Pending or Confirmed.")
{
    public OrderStatus Status { get; } = status;
}
