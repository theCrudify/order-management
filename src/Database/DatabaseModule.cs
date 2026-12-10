using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Common.Infrastructure.Persistence;

namespace OrderManagement.Database;

public static class DatabaseModule
{
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        services.AddDbContext<OmsDbContext>(options => options.UseOmsNpgsql(connectionString));
        // Repositories ask for DbContext; they never need to know every table, only their own.
        services.AddScoped<DbContext>(provider => provider.GetRequiredService<OmsDbContext>());
        return services;
    }
}
