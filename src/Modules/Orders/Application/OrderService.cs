using Microsoft.Extensions.Logging;
using OrderManagement.Common.Application;
using OrderManagement.Common.Application.Security;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Identity.Application.Users;
using OrderManagement.Orders.Domain;
using OrderManagement.Products.Application;
using OrderManagement.Products.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Exceptions;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Orders.Application;

public sealed partial class OrderService(
    IOrderRepository orders,
    IProductRepository products,
    IStockLedger stock,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<OrderService> logger)
{
    public async Task<OrderResponse> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Everything that can be rejected without touching stock is checked before the transaction opens,
        // so the transaction holds row locks only for the deductions and the insert.
        await EnsureMayOrderForAsync(request.CustomerId, cancellationToken);
        return await unitOfWork.ExecuteInTransactionAsync(ct => CreateWithinTransactionAsync(request, ct), cancellationToken);
    }

    /// <summary>
    /// Deducts stock and stores the order. Must run inside a transaction opened by the caller: if any item
    /// cannot be fulfilled the exception rolls back the deductions already made for the other items.
    /// </summary>
    public async Task<OrderResponse> CreateWithinTransactionAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Same product twice is merged, and products are always locked in the same order. Two orders for
        // [P1, P2] and [P2, P1] would otherwise each hold one row lock and wait for the other: a deadlock.
        var lines = request.Items
            .GroupBy(i => i.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(i => i.Quantity)))
            .OrderBy(l => l.ProductId);

        var items = new List<OrderItem>();
        foreach (var (productId, quantity) in lines)
        {
            var deducted = await stock.TryDeductAsync(productId, quantity, cancellationToken);
            if (deducted is null)
            {
                throw await ExplainFailedDeductionAsync(productId, quantity, cancellationToken);
            }

            // Name and price come from the very statement that took the stock, so a concurrent price
            // change cannot slip in between "read price" and "reserve stock".
            items.Add(OrderItem.Create(deducted.ProductId, deducted.Name, deducted.Price, quantity));
        }

        var order = Order.Create(request.CustomerId, request.ShippingAddress.Trim(), items, currentUser.ToActor(), clock.GetUtcNow());
        orders.Add(order);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        LogOrderCreated(order.Id, order.DisplayNumber, order.CustomerId, currentUser.Id, order.Items.Count, order.TotalAmount);
        return order.ToResponse();
    }

    public async Task<OrderResponse> GetAsync(Guid id, CancellationToken cancellationToken) =>
        (await GetAccessibleAsync(id, includeHistory: false, cancellationToken)).ToResponse();

    public async Task<IReadOnlyList<OrderStatusHistoryResponse>> GetHistoryAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await GetAccessibleAsync(id, includeHistory: true, cancellationToken);
        return [.. order.StatusHistory.OrderBy(h => h.ChangedAt).ThenBy(h => h.Id).Select(h => h.ToResponse())];
    }

    public async Task<PagedResponse<OrderListItemResponse>> SearchAsync(OrderQueryParameters query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var customerId = query.CustomerId;
        if (!currentUser.HasPermission(Permissions.OrdersReadAll))
        {
            // Without "read all" the list is always the caller's own; asking for someone else's is refused outright.
            if (customerId is not null && customerId != currentUser.Id)
            {
                throw new ForbiddenException(Permissions.OrdersReadAll, "You can only list your own orders.");
            }

            customerId = currentUser.Id;
        }

        var search = new OrderSearch(
            query.Status is null ? null : Enum.Parse<OrderStatus>(query.Status, ignoreCase: true),
            customerId,
            query.FromDate?.ToUniversalTime(),
            ExclusiveEnd(query.ToDate),
            new PageRequest(query.Page, query.PageSize),
            query.SortBy ?? OrderSort.CreatedAt,
            Descending: !string.Equals(query.SortDir, "asc", StringComparison.OrdinalIgnoreCase));
        var page = await orders.SearchAsync(search, cancellationToken);
        return new PagedResponse<OrderListItemResponse>(page.Items, page.Page, page.PageSize, page.TotalItems, page.TotalPages);
    }

    /// <summary>A date without a time of day means "that whole day"; anything else is inclusive to the tick.</summary>
    private static DateTimeOffset? ExclusiveEnd(DateTimeOffset? toDate) => toDate switch
    {
        null => null,
        { TimeOfDay.Ticks: 0 } date => date.AddDays(1).ToUniversalTime(),
        { } instant => instant.AddTicks(TimeSpan.TicksPerMicrosecond).ToUniversalTime(),
    };

    private async Task<Order> GetAccessibleAsync(Guid id, bool includeHistory, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(id, includeHistory, cancellationToken);

        // Someone else's order looks exactly like a missing one, so order ids cannot be probed.
        var visible = order is not null
            && (currentUser.HasPermission(Permissions.OrdersReadAll) || order.CustomerId == currentUser.Id);
        return visible ? order! : throw new NotFoundException(ErrorCodes.OrderNotFound, "Order", id);
    }

    private async Task EnsureMayOrderForAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(Permissions.OrdersCreateAny))
        {
            if (customerId != currentUser.Id)
            {
                throw new ForbiddenException(Permissions.OrdersCreateAny, "You can only place orders for yourself.");
            }

            return;
        }

        if (!await users.IsActiveCustomerAsync(customerId, cancellationToken))
        {
            throw new BusinessRuleException(ErrorCodes.UnknownCustomer, $"Customer '{customerId}' does not exist or is not active.");
        }
    }

    private async Task<DomainException> ExplainFailedDeductionAsync(Guid productId, int requested, CancellationToken cancellationToken)
    {
        var product = await products.GetByIdAsync(productId, cancellationToken);
        if (product is null)
        {
            return new NotFoundException(ErrorCodes.ProductNotFound, "Product", productId);
        }

        LogStockInsufficient(productId, requested, product.StockQuantity);
        return new InsufficientStockException(productId, requested, product.StockQuantity);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "OrderCreated {OrderId} {OrderNumber} {CustomerId} {UserId} {ItemCount} {TotalAmount}")]
    private partial void LogOrderCreated(Guid orderId, string orderNumber, Guid customerId, Guid userId, int itemCount, decimal totalAmount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "StockInsufficient {ProductId} {Requested} {Available}")]
    private partial void LogStockInsufficient(Guid productId, int requested, int available);
}
