using Microsoft.Extensions.DependencyInjection;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.IntegrationTests.Database;
using OrderManagement.Products.Application;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Products;

[Collection(ApiTests.Name)]
public sealed class StockLedgerTests(IntegrationApiFactory factory) : ApiTestBase(factory)
{
    private readonly Guid _productId = Guid.NewGuid();

    [Fact]
    public async Task Deduct_TakesStock_AndReturnsTheSnapshotOfNameAndPrice()
    {
        await Factory.Database.InsertProductAsync(_productId, stock: 15, Ct, name: "Product X");

        var result = await WithLedgerAsync(ledger => ledger.TryDeductAsync(_productId, 10, Ct));

        result.ShouldBe(new StockDeductionResult(_productId, "Product X", 1000m, 5));
        (await StockAsync()).ShouldBe(5);
        (await Factory.Database.ScalarAsync<int>($"SELECT version FROM oms.products WHERE id = '{_productId}'", Ct)).ShouldBe(2);
    }

    [Fact]
    public async Task Deduct_MoreThanAvailable_ChangesNothing()
    {
        await Factory.Database.InsertProductAsync(_productId, stock: 5, Ct);

        (await WithLedgerAsync(ledger => ledger.TryDeductAsync(_productId, 6, Ct))).ShouldBeNull();
        (await WithLedgerAsync(ledger => ledger.TryDeductAsync(Guid.NewGuid(), 1, Ct))).ShouldBeNull();

        (await StockAsync()).ShouldBe(5);
        (await WithLedgerAsync(ledger => ledger.TryDeductAsync(_productId, 5, Ct)))!.RemainingStock.ShouldBe(0);
    }

    [Fact]
    public async Task Restore_AddsStockBack()
    {
        await Factory.Database.InsertProductAsync(_productId, stock: 5, Ct);

        (await WithLedgerAsync(ledger => ledger.RestoreAsync(_productId, 10, Ct))).ShouldBe(15);
        (await WithLedgerAsync(ledger => ledger.RestoreAsync(Guid.NewGuid(), 10, Ct))).ShouldBeNull();
    }

    [Fact]
    public async Task FiftyConcurrentDeductions_NeverOversell()
    {
        await Factory.Database.InsertProductAsync(_productId, stock: 20, Ct);

        var results = await ConcurrentRunner.RunAsync(50, _ => WithLedgerAsync(ledger => ledger.TryDeductAsync(_productId, 1, Ct)));

        results.Count(r => r is not null).ShouldBe(20);
        results.Where(r => r is not null).Select(r => r!.RemainingStock).ShouldBeUnique();
        (await StockAsync()).ShouldBe(0);
    }

    private async Task<T> WithLedgerAsync<T>(Func<IStockLedger, Task<T>> action)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IStockLedger>());
    }

    private Task<int> StockAsync() => Factory.Database.ScalarAsync<int>($"SELECT stock_quantity FROM oms.products WHERE id = '{_productId}'", Ct);
}
