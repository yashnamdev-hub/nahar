using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace MC.DMS.Infrastructure.Persistence;

/// <summary>
/// Creates SqlConnections for read-write and read-only database access.
/// Connection pooling is handled by SqlClient's built-in pooling (configured via connection string parameters
/// such as Min Pool Size, Max Pool Size).
/// </summary>
public sealed class SqlConnectionFactory : IDbConnectionFactory
{
    private readonly string _writeConnectionString;
    private readonly string _readConnectionString;

    public SqlConnectionFactory(IConfiguration configuration)
    {
        _writeConnectionString = configuration.GetConnectionString("WriteDb")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "A 'WriteDb' or 'DefaultConnection' connection string must be configured.");

        // Fall back to the write connection string if no read replica is configured.
        _readConnectionString = configuration.GetConnectionString("ReadDb")
            ?? _writeConnectionString;
    }

    /// <inheritdoc />
    public async Task<DbConnection> CreateConnectionAsync(CancellationToken ct = default)
    {
        var connection = new SqlConnection(_writeConnectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    /// <inheritdoc />
    public async Task<DbConnection> CreateReadOnlyConnectionAsync(CancellationToken ct = default)
    {
        var connection = new SqlConnection(_readConnectionString);
        await connection.OpenAsync(ct);
        return connection;
    }
}
