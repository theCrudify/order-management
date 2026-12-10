using OrderManagement.Identity.Infrastructure.Seeding;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Testing.Fixtures;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Database;

/// <summary>The SQL seed files are written by hand; these tests keep them in step with the code and with each other.</summary>
[Collection(DatabaseTests.Name)]
public sealed class SeedConsistencyTests(PostgresContainerFixture db)
{
    private const string DemoOrders = "id::text LIKE '50000000-0000-0000-0000-%'";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SeedPermissionsAndRoles_MatchTheDefinitionsInCode()
    {
        await db.ExecuteFileAsync("database/seed.sql", Ct);
        await db.ExecuteFileAsync("database/seed.sql", Ct);

        var permissions = await db.ScalarAsync<string>(
            "SELECT string_agg(code || '|' || description || '|' || group_name, ';' ORDER BY code) FROM oms.permissions WHERE code NOT LIKE 'test.%'", Ct);
        permissions.ShouldBe(string.Join(';', Permissions.All.OrderBy(p => p.Code, StringComparer.Ordinal).Select(p => $"{p.Code}|{p.Description}|{p.Group}")));

        foreach (var role in SystemRoles.All)
        {
            var row = await db.ScalarAsync<string>(
                $"""
                SELECT r.name || '|' || r.description || '|' || r.is_system || '|' ||
                       (SELECT string_agg(permission_code, ',' ORDER BY permission_code) FROM oms.role_permissions WHERE role_id = r.id)
                FROM oms.roles r WHERE r.id = '{role.Id}'
                """,
                Ct);
            row.ShouldBe($"{role.Name}|{role.Description}|true|{string.Join(',', role.Permissions.Order(StringComparer.Ordinal))}");
        }
    }

    [Fact]
    public async Task DemoOrders_AreConsistent_Rerunnable_AndRemovable()
    {
        await db.ExecuteFileAsync("database/seed.sql", Ct);
        foreach (var account in DemoAccounts.All)
        {
            await db.ExecuteAsync(
                $"""
                INSERT INTO oms.users (id, email, full_name, is_active, token_version, failed_login_count, created_at, updated_at)
                VALUES ('{account.Id}', '{account.Email}', '{account.FullName}', true, 1, 0, now(), now()) ON CONFLICT DO NOTHING
                """,
                Ct);
            await db.ExecuteAsync(
                $"INSERT INTO oms.user_roles (user_id, role_id, assigned_at) VALUES ('{account.Id}', '{account.RoleId}', now()) ON CONFLICT DO NOTHING", Ct);
        }

        await db.ExecuteFileAsync("database/seed-demo.sql", Ct);
        await db.ExecuteFileAsync("database/seed-demo.sql", Ct);

        (await CountAsync($"oms.orders WHERE {DemoOrders}")).ShouldBe(30);
        (await db.ScalarAsync<long>($"SELECT count(DISTINCT status) FROM oms.orders WHERE {DemoOrders}", Ct)).ShouldBe(5);
        (await db.ScalarAsync<long>($"SELECT count(DISTINCT customer_id) FROM oms.orders WHERE {DemoOrders}", Ct)).ShouldBe(5);
        (await db.ScalarAsync<bool>($"SELECT min(created_at) < now() - interval '50 days' FROM oms.orders WHERE {DemoOrders}", Ct)).ShouldBeTrue();

        // Every demo order belongs to a Customer, adds up, and ends its history on its current status.
        (await CountAsync(
            $"oms.orders o WHERE {DemoOrders} AND NOT EXISTS (SELECT 1 FROM oms.user_roles ur WHERE ur.user_id = o.customer_id AND ur.role_id = '{SystemRoles.CustomerId}')"))
            .ShouldBe(0);
        (await CountAsync(
            $"oms.orders o WHERE {DemoOrders} AND total_amount <> (SELECT sum(line_total) FROM oms.order_items i WHERE i.order_id = o.id)")).ShouldBe(0);
        (await CountAsync($"oms.order_items i JOIN oms.orders o ON o.id = i.order_id WHERE o.{DemoOrders} AND i.line_total <> i.unit_price * i.quantity")).ShouldBe(0);
        (await CountAsync(
            $"""
            oms.orders o WHERE {DemoOrders} AND status <>
              (SELECT to_status FROM oms.order_status_history h WHERE h.order_id = o.id ORDER BY changed_at DESC, id DESC LIMIT 1)
            """)).ShouldBe(0);
        (await CountAsync($"oms.orders o WHERE {DemoOrders} AND version <> (SELECT count(*) FROM oms.order_status_history h WHERE h.order_id = o.id)")).ShouldBe(0);
        (await CountAsync($"oms.orders WHERE {DemoOrders} AND (status = 'Cancelled') <> (cancelled_at IS NOT NULL)")).ShouldBe(0);

        await db.ExecuteFileAsync("database/reset-demo.sql", Ct);

        (await CountAsync($"oms.orders WHERE {DemoOrders}")).ShouldBe(0);
        (await CountAsync("oms.order_items WHERE id::text LIKE '51000000-0000-0000-0000-%'")).ShouldBe(0);
    }

    private Task<long> CountAsync(string fromAndWhere) => db.ScalarAsync<long>($"SELECT count(*) FROM {fromAndWhere}", Ct);
}
