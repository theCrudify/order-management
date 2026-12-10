using OrderManagement.Products.Domain;
using OrderManagement.SharedKernel;

namespace OrderManagement.Products.Application;

public interface IProductRepository
{
    Task<Product?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<PagedResult<Product>> SearchAsync(string? name, PageRequest page, CancellationToken cancellationToken);

    Task<bool> ExistsByNameAsync(string name, Guid? excludeId, CancellationToken cancellationToken);

    /// <summary>Changes name and price in one statement, leaving stock untouched. False when the product does not exist.</summary>
    Task<bool> UpdateDetailsAsync(Guid id, string name, decimal price, DateTimeOffset now, CancellationToken cancellationToken);

    void Add(Product product);
}
