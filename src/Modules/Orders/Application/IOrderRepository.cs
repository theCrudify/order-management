using OrderManagement.Contracts.Orders;
using OrderManagement.Orders.Domain;
using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Application;

public interface IOrderRepository
{
    void Add(Order order);

    /// <summary>Read-only copy with items, and the status history when asked for.</summary>
    Task<Order?> GetByIdAsync(Guid id, bool includeHistory, CancellationToken cancellationToken);

    /// <summary>Tracked order with its items, for a status change guarded by the version column.</summary>
    Task<Order?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>What the order looks like right now and who changed it last; used to explain a conflict.</summary>
    Task<OrderSnapshot?> GetSnapshotAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<OrderListItemResponse>> SearchAsync(OrderSearch search, CancellationToken cancellationToken);
}
