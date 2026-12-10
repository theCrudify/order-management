using OrderManagement.Contracts.Orders;
using OrderManagement.Orders.Domain;
using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Application;

public interface IOrderRepository
{
    void Add(Order order);

    /// <summary>Read-only copy with items, and the status history when asked for.</summary>
    Task<Order?> GetByIdAsync(Guid id, bool includeHistory, CancellationToken cancellationToken);

    Task<PagedResult<OrderListItemResponse>> SearchAsync(OrderSearch search, CancellationToken cancellationToken);
}
