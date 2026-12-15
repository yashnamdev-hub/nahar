using System.Data.Common;
using MC.DMS.Domain.Interfaces;

namespace MC.DMS.Infrastructure.Persistence;

/// <summary>
/// Manages a single DbConnection + DbTransaction lifecycle.
/// Registered as scoped in DI — one transaction per HTTP request scope.
/// </summary>
public sealed class SqlUnitOfWork : IUnitOfWork
{
    private readonly IDbConnectionFactory _connectionFactory;
    private DbConnection? _connection;
    private DbTransaction? _transaction;
    private bool _disposed;

    public SqlUnitOfWork(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    /// <inheritdoc />
    public DbTransaction Transaction =>
        _transaction ?? throw new InvalidOperationException(
            "Transaction has not been started. Call BeginAsync() first.");

    /// <inheritdoc />
    public DbConnection Connection =>
        _connection ?? throw new InvalidOperationException(
            "Connection has not been opened. Call BeginAsync() first.");

    /// <inheritdoc />
    public async Task BeginAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_transaction is not null)
        {
            throw new InvalidOperationException(
                "A transaction is already active. Commit or rollback before beginning a new one.");
        }

        _connection = await _connectionFactory.CreateConnectionAsync(ct);
        _transaction = await _connection.BeginTransactionAsync(ct);
    }

    /// <inheritdoc />
    public async Task CommitAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_transaction is null)
        {
            throw new InvalidOperationException(
                "No active transaction to commit. Call BeginAsync() first.");
        }

        await _transaction.CommitAsync(ct);
    }

    /// <inheritdoc />
    public async Task RollbackAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_transaction is null)
        {
            throw new InvalidOperationException(
                "No active transaction to rollback. Call BeginAsync() first.");
        }

        await _transaction.RollbackAsync(ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;

        if (_transaction is not null)
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }

        _disposed = true;
    }
}
