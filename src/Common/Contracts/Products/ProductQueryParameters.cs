namespace OrderManagement.Contracts.Products;

public sealed record ProductQueryParameters(string? Name = null, int? Page = null, int? PageSize = null);
