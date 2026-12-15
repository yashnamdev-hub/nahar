using System.Data;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for IP whitelist records using stored procedures.
/// </summary>
public sealed class IpWhitelistRepository : IIpWhitelistRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public IpWhitelistRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<IpWhitelistRecord>> GetAllActiveAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ipwhitelist_get_all_active", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        var results = new List<IpWhitelistRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var descOrdinal = reader.GetOrdinal("sdescription");
            results.Add(new IpWhitelistRecord
            {
                Id = reader.GetInt32(reader.GetOrdinal("uid")),
                IpAddress = reader.GetString(reader.GetOrdinal("sip_address")),
                Description = reader.IsDBNull(descOrdinal) ? null : reader.GetString(descOrdinal),
                AddedBy = reader.GetInt32(reader.GetOrdinal("uadded_by")),
                IsActive = reader.GetBoolean(reader.GetOrdinal("bis_active")),
                CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at"))
            });
        }

        return results;
    }

    public async Task<bool> IsIpAllowedAsync(string ipAddress, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ipwhitelist_is_allowed", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@ipAddress", SqlDbType.NVarChar, 50) { Value = ipAddress });

        var count = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return count > 0;
    }

    public async Task<int> AddAsync(string ipAddress, string? description, int addedBy, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ipwhitelist_add", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@ipAddress", SqlDbType.NVarChar, 50) { Value = ipAddress });
        cmd.Parameters.Add(new SqlParameter("@description", SqlDbType.NVarChar, 500) { Value = (object?)description ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@addedBy", SqlDbType.Int) { Value = addedBy });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ipwhitelist_deactivate", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }
}
