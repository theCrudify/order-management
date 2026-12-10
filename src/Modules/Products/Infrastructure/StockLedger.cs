using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Infrastructure.Persistence;
using OrderManagement.Products.Application;

namespace OrderManagement.Products.Infrastructure;

internal sealed class StockLedger(DbContext db, TimeProvider clock) : IStockLedger
{
    public async Task<StockDeductionResult?> TryDeductAsync(Guid productId, int quantity, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        var now = clock.GetUtcNow();

        // Check and decrement in ONE statement. Reading the stock first and writing it back later would let
        // two orders both see "15 left" and both take 10. Here the row lock taken by UPDATE makes the second
        // caller re-evaluate "stock_quantity >= quantity" against the committed value, so it matches no row.
        var rows = await db.QueryRawAsync(
            $"""
            UPDATE oms.products
            SET stock_quantity = stock_quantity - {quantity}, version = version + 1, updated_at = {now}
            WHERE id = {productId} AND stock_quantity >= {quantity}
            RETURNING id, name, price, stock_quantity
            """,
            r => new StockDeductionResult(r.GetGuid(0), r.GetString(1), r.GetDecimal(2), r.GetInt32(3)),
            cancellationToken);
        return rows.Count == 1 ? rows[0] : null;
    }

    public async Task<int?> RestoreAsync(Guid productId, int quantity, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        var now = clock.GetUtcNow();

        // Relative update: concurrent restores add up instead of overwriting each other.
        var rows = await db.QueryRawAsync(
            $"""
            UPDATE oms.products
            SET stock_quantity = stock_quantity + {quantity}, version = version + 1, updated_at = {now}
            WHERE id = {productId}
            RETURNING stock_quantity
            """,
            r => r.GetInt32(0),
            cancellationToken);
        return rows.Count == 1 ? rows[0] : null;
    }
}
