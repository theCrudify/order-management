using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Contracts.Orders;
using OrderManagement.Orders.Application;
using OrderManagement.Orders.Domain;
using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Infrastructure;

internal sealed class OrderRepository(DbContext db) : IOrderRepository
{
    public void Add(Order order) => db.Set<Order>().Add(order);

    public Task<Order?> GetByIdAsync(Guid id, bool includeHistory, CancellationToken cancellationToken)
    {
        var query = db.Set<Order>().AsNoTracking().Include(o => o.Items).AsSplitQuery();
        if (includeHistory)
        {
            query = query.Include(o => o.StatusHistory);
        }

        return query.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
    }

    public Task<Order?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Order>().Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<OrderSnapshot?> GetSnapshotAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Set<Order>().AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new
            {
                o.OrderNumber,
                o.Status,
                o.Version,
                LastChangedBy = o.StatusHistory.OrderByDescending(h => h.ChangedAt).ThenByDescending(h => h.Id).Select(h => h.ChangedBy).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new OrderSnapshot(string.Create(CultureInfo.InvariantCulture, $"ORD-{row.OrderNumber:D6}"), row.Status, row.Version, row.LastChangedBy);
    }

    public async Task<PagedResult<OrderListItemResponse>> SearchAsync(OrderSearch search, CancellationToken cancellationToken)
    {
        var query = db.Set<Order>().AsNoTracking();
        if (search.Status is { } status)
        {
            query = query.Where(o => o.Status == status);
        }

        if (search.CustomerId is { } customerId)
        {
            query = query.Where(o => o.CustomerId == customerId);
        }

        if (search.From is { } from)
        {
            query = query.Where(o => o.CreatedAt >= from);
        }

        if (search.ToExclusive is { } toExclusive)
        {
            query = query.Where(o => o.CreatedAt < toExclusive);
        }

        var total = await query.LongCountAsync(cancellationToken);

        // The id breaks ties, so an order can never show up on two pages or fall between them.
        var sorted = (search.SortBy.ToUpperInvariant(), search.Descending) switch
        {
            ("TOTALAMOUNT", true) => query.OrderByDescending(o => o.TotalAmount).ThenByDescending(o => o.Id),
            ("TOTALAMOUNT", false) => query.OrderBy(o => o.TotalAmount).ThenBy(o => o.Id),
            ("ORDERNUMBER", true) => query.OrderByDescending(o => o.OrderNumber),
            ("ORDERNUMBER", false) => query.OrderBy(o => o.OrderNumber),
            (_, true) => query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id),
            _ => query.OrderBy(o => o.CreatedAt).ThenBy(o => o.Id),
        };

        // Projected in SQL: the list never loads item rows, only counts them.
        var rows = await sorted
            .Skip(search.Page.Skip)
            .Take(search.Page.PageSize)
            .Select(o => new { o.Id, o.OrderNumber, o.CustomerId, o.Status, ItemCount = o.Items.Count, o.TotalAmount, o.CreatedAt, o.UpdatedAt })
            .ToListAsync(cancellationToken);
        var items = rows.ConvertAll(o => new OrderListItemResponse(
            o.Id, string.Create(CultureInfo.InvariantCulture, $"ORD-{o.OrderNumber:D6}"), o.CustomerId, o.Status.ToString(), o.ItemCount, o.TotalAmount, o.CreatedAt, o.UpdatedAt));
        return new PagedResult<OrderListItemResponse>(items, search.Page.Page, search.Page.PageSize, total);
    }
}
