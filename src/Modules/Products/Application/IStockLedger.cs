namespace OrderManagement.Products.Application;

/// <summary>
/// The only place stock changes. Each call is one atomic statement, so concurrent callers can never
/// oversell or lose an update; callers run it inside their own transaction.
/// </summary>
public interface IStockLedger
{
    /// <summary>Takes <paramref name="quantity"/> from stock if that much is available. Null when it is not, or the product is unknown.</summary>
    Task<StockDeductionResult?> TryDeductAsync(Guid productId, int quantity, CancellationToken cancellationToken);

    /// <summary>Adds <paramref name="quantity"/> back (cancellation or restock) and returns the new stock. Null when the product is unknown.</summary>
    Task<int?> RestoreAsync(Guid productId, int quantity, CancellationToken cancellationToken);
}
