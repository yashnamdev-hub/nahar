using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for ward (block) CRUD operations using [master].[sp_Ward_CRUD].
/// </summary>
public sealed class WardRepository : IWardRepository
{
    private const string ProcedureName = "[master].[sp_Ward_CRUD]";
    private readonly IDbConnectionFactory _connectionFactory;

    public WardRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<WardRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetById");
        cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            return MapRecord(reader);

        return null;
    }

    public async Task<IReadOnlyList<WardWithCountRecord>> GetAllWithCountsAsync(
        int? zoneId = null,
        bool includeInactive = false,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetAllWithCounts");
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@bIncludeInactive", SqlDbType.Bit) { Value = includeInactive });

        var results = new List<WardWithCountRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var zoneNameOrd = reader.GetOrdinal("ZoneName");
            var nameOrd = reader.GetOrdinal("Name");
            var rawName = reader.IsDBNull(nameOrd) ? null : reader.GetString(nameOrd);

            results.Add(new WardWithCountRecord
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                ZoneId = reader.GetInt32(reader.GetOrdinal("ZoneId")),
                ZoneName = reader.IsDBNull(zoneNameOrd) ? null : reader.GetString(zoneNameOrd),
                WardNumber = reader.GetInt32(reader.GetOrdinal("WardNumber")),
                Name = NormalizeWardDisplay(rawName),
                IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
                DocumentCount = reader.GetInt32(reader.GetOrdinal("DocumentCount")),
                CreatedAt = ReadDateTimeNullable(reader, "CreatedAt"),
                UpdatedAt = ReadDateTimeNullable(reader, "UpdatedAt")
            });
        }

        return results;
    }

    public async Task<PagedResult<WardRecord>> GetPagedAsync(
        PaginationParams pagination,
        WardFilterParams? filter = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        await using var countCmd = CreateCommand(connection, "GetCountPaged");
        countCmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)filter?.ZoneId ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = (object?)filter?.IsActive ?? DBNull.Value });

        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));
        if (totalCount == 0)
            return PagedResult<WardRecord>.Empty(pagination.Page, pagination.PageSize);

        await using var cmd = CreateCommand(connection, "GetPaged");
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)filter?.ZoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = (object?)filter?.IsActive ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<WardRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            items.Add(MapRecord(reader));

        return new PagedResult<WardRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<bool> ExistsByNameAsync(int zoneId, string name, int? excludeId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "ExistsByName");
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = zoneId });
        cmd.Parameters.Add(new SqlParameter("@sWardName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@iExcludeId", SqlDbType.Int) { Value = (object?)excludeId ?? DBNull.Value });

        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task<int> CreateAsync(int zoneId, int wardNumber, string? name, CancellationToken ct = default, int createdBy = 0)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Create");
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = zoneId });
        cmd.Parameters.Add(new SqlParameter("@iWardNumber", SqlDbType.Int) { Value = wardNumber });
        cmd.Parameters.Add(new SqlParameter("@sWardName", SqlDbType.NVarChar, 200) { Value = (object?)name?.Trim() ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = createdBy > 0 ? createdBy : DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    public async Task<bool> UpdateAsync(
        int id,
        int wardNumber,
        string? name,
        CancellationToken ct = default,
        int? zoneId = null,
        bool? isActive = null,
        int updatedBy = 0)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Update");
        cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = zoneId is > 0 ? zoneId.Value : DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iWardNumber", SqlDbType.Int) { Value = wardNumber > 0 ? wardNumber : DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sWardName", SqlDbType.NVarChar, 200) { Value = (object?)name?.Trim() ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = (object?)isActive ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = updatedBy > 0 ? updatedBy : DBNull.Value });

        var rowsAffected = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return rowsAffected > 0;
    }

    public async Task<bool> ActivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Activate");
        cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = id });

        var rowsAffected = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return rowsAffected > 0;
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Delete");
        cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = id });

        var rowsAffected = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return rowsAffected > 0;
    }

    private static SqlCommand CreateCommand(IDbConnection connection, string action)
    {
        var cmd = new SqlCommand(ProcedureName, (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 30) { Value = action });
        return cmd;
    }

    private static WardRecord MapRecord(DbDataReader reader)
    {
        var zoneNameOrd = reader.GetOrdinal("ZoneName");
        var nameOrd = reader.GetOrdinal("Name");
        var rawName = reader.IsDBNull(nameOrd) ? null : reader.GetString(nameOrd);

        return new WardRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("Id")),
            ZoneId = reader.GetInt32(reader.GetOrdinal("ZoneId")),
            ZoneName = reader.IsDBNull(zoneNameOrd) ? null : reader.GetString(zoneNameOrd),
            WardNumber = reader.GetInt32(reader.GetOrdinal("WardNumber")),
            Name = NormalizeWardDisplay(rawName),
            IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
            CreatedAt = ReadDateTimeNullable(reader, "CreatedAt") ?? DateTime.UtcNow,
            UpdatedAt = ReadDateTimeNullable(reader, "UpdatedAt") ?? DateTime.UtcNow
        };
    }

    private static DateTime? ReadDateTimeNullable(DbDataReader reader, string columnName)
    {
        var ord = reader.GetOrdinal(columnName);
        if (reader.IsDBNull(ord)) return null;
        var val = reader.GetValue(ord);
        return val switch
        {
            DateTime dt => dt,
            DateTimeOffset dto => dto.LocalDateTime,
            _ => Convert.ToDateTime(val)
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
