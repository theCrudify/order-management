namespace OrderManagement.Contracts.Products;

/// <summary>Stock is not part of an update: it only changes through orders and restocking.</summary>
public sealed record UpdateProductRequest(string Name, decimal Price);
