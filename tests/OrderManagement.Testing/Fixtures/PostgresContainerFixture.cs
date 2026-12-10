using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderManagement.Common.Infrastructure.Persistence;
using OrderManagement.Database;
using Testcontainers.PostgreSql;
using Xunit;

namespace OrderManagement.Testing.Fixtures;

/// <summary>
/// A real, migrated PostgreSQL database for one test collection. Starts a container by default; when
/// <see cref="ExternalServerVariable"/> holds a connection string, a throwaway database is created on that
/// server instead (for machines without a container runtime).
/// </summary>
public sealed class PostgresContainerFixture : IAsyncLifetime
{
    public const string ExternalServerVariable = "OMS_TEST_POSTGRES";

    private PostgreSqlContainer? _container;
    private string? _externalServer;
    private string? _databaseName;

    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        _externalServer = Environment.GetEnvironmentVariable(ExternalServerVariable);
        if (string.IsNullOrWhiteSpace(_externalServer))
        {
            _container = new PostgreSqlBuilder("postgres:17-alpine").Build();
            await _container.StartAsync();
            ConnectionString = _container.GetConnectionString();
        }
        else
        {
            _databaseName = $"oms_test_{Guid.NewGuid():N}";
            await ExecuteOnServerAsync($"CREATE DATABASE {_databaseName}");
            ConnectionString = new NpgsqlConnectionStringBuilder(_externalServer) { Database = _databaseName }.ConnectionString;
        }

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
        else if (_databaseName is not null)
        {
            await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS {_databaseName} WITH (FORCE)");
        }
    }

    public OmsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<OmsDbContext>().UseOmsNpgsql(ConnectionString).Options;
        return new OmsDbContext((DbContextOptions<OmsDbContext>)options);
    }

    public async Task<int> ExecuteAsync(string sql, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<T> ScalarAsync<T>(string sql, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return (T)Convert.ChangeType(value!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Runs a SQL file addressed relative to the repository root, e.g. <c>database/seed.sql</c>.</summary>
    public async Task ExecuteFileAsync(string repoRelativePath, CancellationToken cancellationToken = default)
    {
        var sql = await File.ReadAllTextAsync(RepoPaths.Resolve(repoRelativePath), cancellationToken);
        await ExecuteAsync(sql, cancellationToken);
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_externalServer);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
