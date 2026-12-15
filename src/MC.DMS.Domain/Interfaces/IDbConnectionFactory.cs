using System.Data.Common;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Abstracts database connection creation. Supports read/write separation
/// via primary and read replica connection strings.
/// </summary>
public interface IDbConnectionFactory
{
    /// <summary>
    /// Creates and opens a connection to the primary (write) database.
    /// </summary>
    Task<DbConnection> CreateConnectionAsync(CancellationToken ct = default);

    /// <summary>
    /// Creates and opens a connection to the read replica database.
    /// Falls back to the primary connection if no replica is configured.
    /// </summary>
    Task<DbConnection> CreateReadOnlyConnectionAsync(CancellationToken ct = default);
}
