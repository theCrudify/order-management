namespace OrderManagement.Products.Application;

/// <summary>Name and price as they were in the very statement that took the stock: the snapshot an order line keeps.</summary>
public sealed record StockDeductionResult(Guid ProductId, string Name, decimal Price, int RemainingStock);
