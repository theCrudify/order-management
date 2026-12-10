using Microsoft.Extensions.DependencyInjection;

namespace OrderManagement.Products.Infrastructure;

/// <summary>Products and their stock.</summary>
public static class ProductsModule
{
    public static IServiceCollection AddProductsModule(this IServiceCollection services)
    {
        return services;
    }
}
