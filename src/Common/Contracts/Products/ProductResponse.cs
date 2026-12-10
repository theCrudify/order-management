namespace OrderManagement.Contracts.Products;

public sealed record ProductResponse(Guid Id, string Name, int StockQuantity, decimal Price, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
