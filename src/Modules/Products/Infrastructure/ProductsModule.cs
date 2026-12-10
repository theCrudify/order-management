using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Products.Application;

namespace OrderManagement.Products.Infrastructure;

/// <summary>Products and their stock.</summary>
public static class ProductsModule
{
    public static IServiceCollection AddProductsModule(this IServiceCollection services)
    {
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IStockLedger, StockLedger>();
        services.AddScoped<ProductService>();
        return services;
    }
}
