using OrderManagement.Testing.Fixtures;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Database;

[Collection(DatabaseTests.Name)]
public sealed class SeedTests(PostgresContainerFixture db)
{
    private const string SeedProducts = "FROM oms.products WHERE id::text LIKE '10000000-0000-0000-0000-%'";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seed_Creates12ProductsIncludingProductXWithStock15()
    {
        await db.ExecuteFileAsync("database/seed.sql", Ct);

        (await db.ScalarAsync<long>($"SELECT count(*) {SeedProducts}", Ct)).ShouldBe(12);
        (await db.ScalarAsync<int>("SELECT stock_quantity FROM oms.products WHERE name = 'Product X'", Ct)).ShouldBe(15);
        (await db.ScalarAsync<long>($"SELECT count(*) {SeedProducts} AND stock_quantity = 0", Ct)).ShouldBe(1);
        (await db.ScalarAsync<long>($"SELECT count(*) {SeedProducts} AND stock_quantity = 1", Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Seed_RunTwice_DoesNotDuplicateRows()
    {
        await db.ExecuteFileAsync("database/seed.sql", Ct);
        var before = await db.ScalarAsync<long>("SELECT count(*) FROM oms.products", Ct);

        await db.ExecuteFileAsync("database/seed.sql", Ct);

        (await db.ScalarAsync<long>("SELECT count(*) FROM oms.products", Ct)).ShouldBe(before);
    }

    [Fact]
    public async Task SchemaScript_IsRerunnableOnAMigratedDatabase()
    {
        await db.ExecuteFileAsync("database/schema.sql", Ct);

        (await db.ScalarAsync<long>("SELECT count(*) FROM oms.__ef_migrations_history", Ct)).ShouldBeGreaterThan(0);
    }
}
