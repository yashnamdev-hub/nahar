using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for document retention policy records using stored procedures.
/// </summary>
public sealed class RetentionPolicyRepository : IRetentionPolicyRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public RetentionPolicyRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<RetentionPolicyRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_retentionpolicy_get_by_id", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            return MapRecord(reader);
        return null;
    }

    public async Task<IReadOnlyList<RetentionPolicyRecord>> GetAllActiveAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_retentionpolicy_get_all_active", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        var results = new List<RetentionPolicyRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            results.Add(MapRecord(reader));
        return results;
    }

    public async Task<RetentionPolicyRecord?> GetByCategoryIdAsync(int categoryId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_retentionpolicy_get_by_category_id", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@categoryId", SqlDbType.Int) { Value = categoryId });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            return MapRecord(reader);
        return null;
    }

    public async Task<int> CreateAsync(int categoryId, int retentionDays, string action, int createdBy, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_retentionpolicy_insert", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@categoryId", SqlDbType.Int) { Value = categoryId });
        cmd.Parameters.Add(new SqlParameter("@retentionDays", SqlDbType.Int) { Value = retentionDays });
        cmd.Parameters.Add(new SqlParameter("@action", SqlDbType.NVarChar, 50) { Value = action });
        cmd.Parameters.Add(new SqlParameter("@createdBy", SqlDbType.Int) { Value = createdBy });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<bool> UpdateAsync(int id, int retentionDays, string action, bool isActive, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_retentionpolicy_update", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@retentionDays", SqlDbType.Int) { Value = retentionDays });
        cmd.Parameters.Add(new SqlParameter("@action", SqlDbType.NVarChar, 50) { Value = action });
        cmd.Parameters.Add(new SqlParameter("@isActive", SqlDbType.Bit) { Value = isActive });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_retentionpolicy_deactivate", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    private static RetentionPolicyRecord MapRecord(DbDataReader reader)
    {
        return new RetentionPolicyRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("uid")),
            CategoryId = reader.GetInt32(reader.GetOrdinal("ucategory_id")),
            RetentionDays = reader.GetInt32(reader.GetOrdinal("iretention_days")),
            Action = reader.GetString(reader.GetOrdinal("saction")),
            IsActive = reader.GetBoolean(reader.GetOrdinal("bis_active")),
            CreatedBy = reader.GetInt32(reader.GetOrdinal("ucreated_by")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
        };
    }
}
