using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Infrastructure.Persistence;
using OrderManagement.Products.Application;
using OrderManagement.Products.Domain;
using OrderManagement.SharedKernel;

namespace OrderManagement.Products.Infrastructure;

internal sealed class ProductRepository(DbContext db) : IProductRepository
{
    public Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Product>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Set<Product>().AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);

    public async Task<PagedResult<Product>> SearchAsync(string? name, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Set<Product>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(name))
        {
            query = query.Where(p => EF.Functions.ILike(p.Name, "%" + LikePattern.Escape(name) + "%", LikePattern.EscapeCharacter));
        }

        var total = await query.LongCountAsync(cancellationToken);

        // Name alone is unique today, but the id keeps paging stable should that ever change.
        var items = await query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        return new PagedResult<Product>(items, page.Page, page.PageSize, total);
    }

    public Task<bool> ExistsByNameAsync(string name, Guid? excludeId, CancellationToken cancellationToken) =>
        db.Set<Product>().AnyAsync(p => p.Name == name && p.Id != excludeId, cancellationToken);

    public async Task<bool> UpdateDetailsAsync(Guid id, string name, decimal price, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // A single UPDATE of two columns: it can never write back a stale stock value read earlier.
        var rows = await db.Set<Product>().Where(p => p.Id == id).ExecuteUpdateAsync(
            s => s.SetProperty(p => p.Name, name)
                .SetProperty(p => p.Price, price)
                .SetProperty(p => p.Version, p => p.Version + 1)
                .SetProperty(p => p.UpdatedAt, now),
            cancellationToken);
        return rows == 1;
    }

    public void Add(Product product) => db.Set<Product>().Add(product);
}
