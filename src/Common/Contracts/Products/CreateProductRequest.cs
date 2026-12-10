namespace OrderManagement.Contracts.Products;

public sealed record CreateProductRequest(string Name, int StockQuantity, decimal Price);
