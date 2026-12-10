using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Api.BackgroundJobs;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Orders;

[Collection(ApiTests.Name)]
public sealed class ExpiredDataCleanupTests(IntegrationApiFactory factory) : OrderTestBase(factory)
{
    private ExpiredDataCleanupService Cleanup => Factory.Services.GetRequiredService<ExpiredDataCleanupService>();

    [Fact]
    public async Task RunOnce_DeletesExpiredRecordsAndTokens_AndKeepsTheRest()
    {
        await InsertRecordsAsync("expired", count: 2500, hoursUntilExpiry: -1);
        await InsertRecordsAsync("active", count: 3, hoursUntilExpiry: 1);
        await Factory.LoginAsync(TestUsers.CustomerA);
        await Factory.LoginAsync(TestUsers.CustomerB);
        await Factory.Database.ExecuteAsync($"UPDATE oms.refresh_tokens SET expires_at = now() - interval '1 day' WHERE user_id = '{TestUsers.CustomerA.Id}'", Ct);

        var deleted = await Cleanup.RunOnceAsync(Ct);

        deleted.ShouldBe(2501);
        (await CountAsync("oms.idempotency_records")).ShouldBe(3);
        (await CountAsync("oms.refresh_tokens")).ShouldBe(1);
        (await Cleanup.RunOnceAsync(Ct)).ShouldBe(0);
        AllLoggedText().ShouldContain("IdempotencyCleanup");
    }

    [Fact]
    public async Task TwoInstancesAtOnce_DoNotGetInEachOthersWay()
    {
        await InsertRecordsAsync("expired", count: 3000, hoursUntilExpiry: -1);

        var results = await ConcurrentRunner.RunAsync(2, _ => Cleanup.RunOnceAsync(Ct));

        // Either one skipped because the other held the lock, or it came second and found nothing left.
        results.Sum(r => r ?? 0).ShouldBe(3000);
        results.ShouldContain(r => r == null || r == 0);
        (await CountAsync("oms.idempotency_records")).ShouldBe(0);
    }

    private Task<int> InsertRecordsAsync(string prefix, int count, int hoursUntilExpiry) =>
        Factory.Database.ExecuteAsync(
            $"""
            INSERT INTO oms.idempotency_records (scope, key, request_hash, status, created_at, expires_at)
            SELECT 'test', '{prefix}-' || n, repeat('0', 64), 'Completed', now(), now() + interval '{hoursUntilExpiry} hours'
            FROM generate_series(1, {count}) AS n
            """,
            Ct);
}
