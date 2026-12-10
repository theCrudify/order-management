using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Orders.Application;

namespace OrderManagement.Orders.Infrastructure;

/// <summary>Orders: create, read, list, status changes, cancellation.</summary>
public static class OrdersModule
{
    public static IServiceCollection AddOrdersModule(this IServiceCollection services)
    {
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<OrderService>();
        return services;
    }
}
