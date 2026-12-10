using Microsoft.Extensions.DependencyInjection;

namespace OrderManagement.Orders.Infrastructure;

/// <summary>Orders: create, read, list, status changes, cancellation.</summary>
public static class OrdersModule
{
    public static IServiceCollection AddOrdersModule(this IServiceCollection services)
    {
        return services;
    }
}
