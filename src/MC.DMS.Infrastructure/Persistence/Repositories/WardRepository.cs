using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for ward CRUD operations using stored procedures.
/// </summary>
public sealed class WardRepository : IWardRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public WardRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<WardRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ward_get_by_id", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            return MapRecord(reader);
        return null;
    }

    public async Task<PagedResult<WardRecord>> GetPagedAsync(
        PaginationParams pagination,
        WardFilterParams? filter = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        await using var countCmd = new SqlCommand("sp_ward_count_paged", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)filter?.ZoneId ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@isActive", SqlDbType.Bit) { Value = (object?)filter?.IsActive ?? DBNull.Value });

        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<WardRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        await using var cmd = new SqlCommand("sp_ward_get_paged", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)filter?.ZoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@isActive", SqlDbType.Bit) { Value = (object?)filter?.IsActive ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<WardRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            items.Add(MapRecord(reader));

        return new PagedResult<WardRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<int> CreateAsync(int zoneId, int wardNumber, string? name, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ward_insert", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = zoneId });
        cmd.Parameters.Add(new SqlParameter("@wardNumber", SqlDbType.Int) { Value = wardNumber });
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = (object?)name ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<bool> UpdateAsync(int id, int wardNumber, string? name, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ward_update", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@wardNumber", SqlDbType.Int) { Value = wardNumber });
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = (object?)name ?? DBNull.Value });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ward_deactivate", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    private static WardRecord MapRecord(DbDataReader reader)
    {
        var nameOrdinal = reader.GetOrdinal("sname");
        var rawName = reader.IsDBNull(nameOrdinal) ? null : reader.GetString(nameOrdinal);
        return new WardRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("uid")),
            ZoneId = reader.GetInt32(reader.GetOrdinal("uzone_id")),
            WardNumber = reader.GetInt32(reader.GetOrdinal("iward_number")),
            Name = NormalizeWardDisplay(rawName),
            IsActive = reader.GetBoolean(reader.GetOrdinal("bis_active")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
        };
    }

    private static string? NormalizeWardDisplay(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        return Regex.Replace(
            value,
            @"\bward\b",
            match => char.IsUpper(match.Value[0]) ? "Block" : "block",
            RegexOptions.IgnoreCase);
    }
}
