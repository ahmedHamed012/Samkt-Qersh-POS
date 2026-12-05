using FishRestaurant.Application.Abstractions;
using FishRestaurant.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace FishRestaurant.Infrastructure.Persistence;

internal sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("The record was changed by someone else.", ex);
        }
    }

    public void ExpectVersion(IHasRowVersion entity, byte[] rowVersion)
    {
        ArgumentNullException.ThrowIfNull(rowVersion);
        db.Entry(entity).Property(nameof(IHasRowVersion.RowVersion)).OriginalValue = rowVersion;
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await work(cancellationToken);
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            work,
            async (_, w, ct) =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var result = await w(ct);
                await transaction.CommitAsync(ct);
                return result;
            },
            verifySucceeded: null,
            cancellationToken);
    }
}
