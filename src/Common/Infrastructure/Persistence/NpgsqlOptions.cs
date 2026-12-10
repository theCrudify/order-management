using Microsoft.EntityFrameworkCore;

namespace OrderManagement.Common.Infrastructure.Persistence;

/// <summary>One definition of the provider options, shared by the app, design-time tooling and tests.</summary>
public static class NpgsqlOptions
{
    /// <summary>Every table lives in this schema.</summary>
    public const string Schema = "oms";

    public const string MigrationsHistoryTable = "__ef_migrations_history";

    // EnableRetryOnFailure makes EF reject user-initiated transactions unless they run inside
    // Database.CreateExecutionStrategy().ExecuteAsync(...). Every multi-statement write must go
    // through the unit of work, which wraps the transaction that way.
    public static DbContextOptionsBuilder UseOmsNpgsql(this DbContextOptionsBuilder builder, string? connectionString)
    {
        return builder
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsHistoryTable(MigrationsHistoryTable, Schema)
                .EnableRetryOnFailure(maxRetryCount: 3))
            .UseSnakeCaseNamingConvention();
    }
}
