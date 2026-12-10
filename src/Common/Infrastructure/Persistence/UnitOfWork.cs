using Microsoft.EntityFrameworkCore;
using OrderManagement.Common.Application;
using OrderManagement.SharedKernel.Exceptions;

namespace OrderManagement.Common.Infrastructure.Persistence;

internal sealed class UnitOfWork(DbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The UPDATE carried "WHERE version = <the version we read>" and matched no row: another request won.
            throw new ConcurrencyConflictException("The resource was changed by another request. Reload it and try again.");
        }
    }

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
