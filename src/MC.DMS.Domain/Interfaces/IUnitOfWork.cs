using System.Data.Common;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Manages a database transaction lifecycle (begin, commit, rollback).
/// Registered as scoped — one unit of work per request scope.
/// </summary>
public interface IUnitOfWork : IAsyncDisposable
{
    /// <summary>
    /// The active transaction. Throws if <see cref="BeginAsync"/> has not been called.
    /// Exposed as <see cref="DbTransaction"/> so the Domain layer stays database-agnostic.
    /// </summary>
    DbTransaction Transaction { get; }

    /// <summary>
    /// The active connection. Throws if <see cref="BeginAsync"/> has not been called.
    /// Exposed as <see cref="DbConnection"/> so the Domain layer stays database-agnostic.
    /// </summary>
    DbConnection Connection { get; }

    /// <summary>
    /// Opens a connection and begins a new transaction.
    /// </summary>
    Task BeginAsync(CancellationToken ct = default);

    /// <summary>
    /// Commits the current transaction.
    /// </summary>
    Task CommitAsync(CancellationToken ct = default);

    /// <summary>
    /// Rolls back the current transaction.
    /// </summary>
    Task RollbackAsync(CancellationToken ct = default);
}
