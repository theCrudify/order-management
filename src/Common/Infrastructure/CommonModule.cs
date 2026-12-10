using Microsoft.Extensions.DependencyInjection;

namespace OrderManagement.Common.Infrastructure;

/// <summary>What every module uses: unit of work, idempotency, permission checks, the database clock.</summary>
public static class CommonModule
{
    public static IServiceCollection AddCommonModule(this IServiceCollection services)
    {
        return services;
    }
}
