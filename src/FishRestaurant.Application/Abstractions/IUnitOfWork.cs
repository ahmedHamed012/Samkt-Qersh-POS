namespace FishRestaurant.Application.Abstractions;

/// <summary>One unit of work per use case. Audit rows added through <see cref="Auditing.IAuditTrail"/> are saved in the same transaction.</summary>
public interface IUnitOfWork
{
    /// <summary>Saves all pending changes atomically. Throws <see cref="ConcurrencyConflictException"/> on a rowversion conflict.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs <paramref name="work"/> inside one explicit transaction, under the retrying execution strategy.</summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);

    /// <summary>
    /// Optimistic concurrency for edits made on a screen: the save fails with <see cref="ConcurrencyConflictException"/>
    /// unless the row still has the <paramref name="rowVersion"/> the user started editing from.
    /// </summary>
    void ExpectVersion(Domain.Common.IHasRowVersion entity, byte[] rowVersion);
}

public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException()
    {
    }

    public ConcurrencyConflictException(string message)
        : base(message)
    {
    }

    public ConcurrencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
