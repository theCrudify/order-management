using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderManagement.Database;

namespace OrderManagement.Api.Health;

internal sealed class DatabaseHealthCheck(OmsDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        return await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Database is unreachable.");
    }
}
