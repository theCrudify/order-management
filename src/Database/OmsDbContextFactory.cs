using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using OrderManagement.Common.Infrastructure.Persistence;

namespace OrderManagement.Database;

/// <summary>
/// Used only by <c>dotnet ef</c>. Reads the connection string from the <c>ConnectionStrings__Default</c>
/// environment variable or the API project's user-secrets.
/// </summary>
public sealed class OmsDbContextFactory : IDesignTimeDbContextFactory<OmsDbContext>
{
    private const string ApiUserSecretsId = "ordermanagement-api-7c1d4f0e-2b6a-4e58-9d3b-5f0a8c2e6b11";

    // Lets "migrations add" and "migrations script" run without any database; never used to connect for real work.
    private const string OfflinePlaceholder = "Host=localhost;Database=oms";

    public OmsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? new ConfigurationBuilder().AddUserSecrets(ApiUserSecretsId).Build().GetConnectionString("Default");
        var options = new DbContextOptionsBuilder<OmsDbContext>()
            .UseOmsNpgsql(string.IsNullOrWhiteSpace(connectionString) ? OfflinePlaceholder : connectionString)
            .Options;
        return new OmsDbContext((DbContextOptions<OmsDbContext>)options);
    }
}
