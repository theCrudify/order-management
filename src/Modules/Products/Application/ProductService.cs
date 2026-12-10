using Microsoft.Extensions.Logging;
using OrderManagement.Common.Application;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Products;
using OrderManagement.Products.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Exceptions;

namespace OrderManagement.Products.Application;

/// <summary>A thin product catalogue: enough to seed, demo and restock. Not an inventory module.</summary>
public sealed partial class ProductService(
    IProductRepository products,
    IStockLedger stock,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<ProductService> logger)
{
    public async Task<ProductResponse> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ToResponse(await products.GetByIdAsync(id, cancellationToken) ?? throw NotFound(id));

    public async Task<PagedResponse<ProductResponse>> SearchAsync(ProductQueryParameters query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = await products.SearchAsync(query.Name?.Trim(), new PageRequest(query.Page, query.PageSize), cancellationToken);
        return new PagedResponse<ProductResponse>([.. page.Items.Select(ToResponse)], page.Page, page.PageSize, page.TotalItems, page.TotalPages);
    }

    public async Task<ProductResponse> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.Name.Trim();

        // A friendly message for the common case; the unique index still decides when two requests race.
        await EnsureNameIsFreeAsync(name, excludeId: null, cancellationToken);
        var product = Product.Create(name, request.StockQuantity, request.Price, clock.GetUtcNow());
        products.Add(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(product);
    }

    public async Task<ProductResponse> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.Name.Trim();
        await EnsureNameIsFreeAsync(name, id, cancellationToken);
        if (!await products.UpdateDetailsAsync(id, name, request.Price, clock.GetUtcNow(), cancellationToken))
        {
            throw NotFound(id);
        }

        return await GetAsync(id, cancellationToken);
    }

    public async Task<ProductResponse> RestockAsync(Guid id, RestockProductRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var newStock = await stock.RestoreAsync(id, request.Quantity, cancellationToken) ?? throw NotFound(id);
        LogProductRestocked(id, request.Quantity, newStock);
        return await GetAsync(id, cancellationToken);
    }

    private static ProductResponse ToResponse(Product p) => new(p.Id, p.Name, p.StockQuantity, p.Price, p.Version, p.CreatedAt, p.UpdatedAt);

    private static NotFoundException NotFound(Guid id) => new(ErrorCodes.ProductNotFound, "Product", id);

    private async Task EnsureNameIsFreeAsync(string name, Guid? excludeId, CancellationToken cancellationToken)
    {
        if (await products.ExistsByNameAsync(name, excludeId, cancellationToken))
        {
            throw new DuplicateResourceException($"A product named '{name}' already exists.");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "ProductRestocked {ProductId} {Quantity} {NewStock}")]
    private partial void LogProductRestocked(Guid productId, int quantity, int newStock);
}
