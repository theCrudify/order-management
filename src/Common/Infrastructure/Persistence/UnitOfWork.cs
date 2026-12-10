using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Application;

namespace OrderManagement.Common.Infrastructure.Persistence;

internal sealed class UnitOfWork(DbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await action(cancellationToken);
        }

        // Retry-on-failure is enabled, so EF requires the whole transaction to be a retriable unit.
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            async token =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(token);
                var result = await action(token);
                await transaction.CommitAsync(token);
                return result;
            },
            cancellationToken);
    }
}
