using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderManagement.Testing.Fixtures;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Database;

[Collection(DatabaseTests.Name)]
public sealed class MigrationTests(PostgresContainerFixture db)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migrate_AppliesInitialCreateAndLeavesNothingPending()
    {
        await using var context = db.CreateDbContext();

        (await context.Database.GetAppliedMigrationsAsync(Ct)).ShouldContain(m => m.EndsWith("_InitialCreate", StringComparison.Ordinal));
        (await context.Database.GetPendingMigrationsAsync(Ct)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("id")]
    [InlineData("name")]
    [InlineData("stock_quantity")]
    [InlineData("price")]
    public async Task Products_HasColumnRequiredByTheBrief(string column)
    {
        var count = await db.ScalarAsync<long>(
            $"SELECT count(*) FROM information_schema.columns WHERE table_schema = 'oms' AND table_name = 'products' AND column_name = '{column}'",
            Ct);

        count.ShouldBe(1);
    }

    [Fact]
    public async Task Check_RejectsNegativeStockOnInsert()
    {
        var ex = await Should.ThrowAsync<PostgresException>(() => db.InsertProductAsync(Guid.NewGuid(), stock: -1, Ct));

        ex.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    [Fact]
    public async Task Check_RejectsNegativeStockOnUpdate()
    {
        var id = Guid.NewGuid();
        await db.InsertProductAsync(id, stock: 5, Ct);

        var ex = await Should.ThrowAsync<PostgresException>(
            () => db.ExecuteAsync($"UPDATE oms.products SET stock_quantity = stock_quantity - 6 WHERE id = '{id}'", Ct));

        ex.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
        (await db.ScalarAsync<int>($"SELECT stock_quantity FROM oms.products WHERE id = '{id}'", Ct)).ShouldBe(5);
    }

    [Fact]
    public async Task Unique_RejectsDuplicateProductName()
    {
        var name = "Duplicate " + Guid.NewGuid();
        await db.InsertProductAsync(Guid.NewGuid(), stock: 1, Ct, name);

        var ex = await Should.ThrowAsync<PostgresException>(() => db.InsertProductAsync(Guid.NewGuid(), stock: 1, Ct, name));

        ex.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task Check_RejectsUnknownOrderStatus()
    {
        var ex = await Should.ThrowAsync<PostgresException>(() => db.InsertOrderAsync(Guid.NewGuid(), Ct, status: "Lost"));

        ex.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    [Fact]
    public async Task AllTables_HaveRowLevelSecurityEnabled()
    {
        var unprotected = await db.ScalarAsync<long>(
            """
            SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'oms' AND c.relkind = 'r' AND c.relname <> '__ef_migrations_history' AND NOT c.relrowsecurity
            """,
            Ct);

        unprotected.ShouldBe(0);
    }
}
