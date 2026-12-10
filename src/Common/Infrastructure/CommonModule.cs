using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderManagement.Common.Application;
using OrderManagement.Common.Application.Idempotency;
using OrderManagement.Common.Application.Security;
using OrderManagement.Common.Infrastructure.Idempotency;
using OrderManagement.Common.Infrastructure.Persistence;

namespace OrderManagement.Common.Infrastructure;

/// <summary>What every module uses: unit of work, idempotency, permission checks, the database clock.</summary>
public static class CommonModule
{
    public static IServiceCollection AddCommonModule(this IServiceCollection services)
    {
        services.TryAddSingleton<TimeProvider, DatabasePrecisionTimeProvider>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IPermissionGuard, PermissionGuard>();
        services.AddScoped<IIdempotencyRepository, IdempotencyRepository>();
        services.AddScoped<IdempotentExecutor>();
        services.AddOptions<IdempotencyOptions>().BindConfiguration(IdempotencyOptions.SectionName);
        return services;
    }
}
