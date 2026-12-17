using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for zone CRUD operations using [master].[sp_Zone_CRUD].
/// </summary>
public sealed class ZoneRepository : IZoneRepository
{
    private const string ProcedureName = "[master].[sp_Zone_CRUD]";
    private readonly IDbConnectionFactory _connectionFactory;

    public ZoneRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<ZoneWithCountRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetById");
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            return MapRecord(reader);

        return null;
    }

    public async Task<IReadOnlyList<ZoneWithCountRecord>> GetAllWithCountsAsync(
        bool includeInactive = false,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetAll");
        cmd.Parameters.Add(new SqlParameter("@bIncludeInactive", SqlDbType.Bit) { Value = includeInactive });

        var results = new List<ZoneWithCountRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            results.Add(MapRecord(reader));

        return results;
    }

    public async Task<bool> ExistsByNameAsync(string name, int? excludeId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "ExistsByName");
        cmd.Parameters.Add(new SqlParameter("@sZoneName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@iExcludeId", SqlDbType.Int) { Value = (object?)excludeId ?? DBNull.Value });

        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task<bool> ExistsByCodeAsync(string code, int? excludeId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "ExistsByCode");
        cmd.Parameters.Add(new SqlParameter("@sZoneCode", SqlDbType.NVarChar, 50) { Value = code.Trim() });
        cmd.Parameters.Add(new SqlParameter("@iExcludeId", SqlDbType.Int) { Value = (object?)excludeId ?? DBNull.Value });

        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task<int> CreateAsync(string name, string? code, int createdBy, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Create");
        cmd.Parameters.Add(new SqlParameter("@sZoneName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@sZoneCode", SqlDbType.NVarChar, 50)
        {
            Value = string.IsNullOrWhiteSpace(code) ? DBNull.Value : code.Trim().ToUpperInvariant()
        });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int)
        {
            Value = createdBy > 0 ? createdBy : DBNull.Value
        });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    public async Task<bool> UpdateAsync(int id, string name, string? code, bool isActive, int updatedBy, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Update");
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@sZoneName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@sZoneCode", SqlDbType.NVarChar, 50)
        {
            Value = string.IsNullOrWhiteSpace(code) ? DBNull.Value : code.Trim().ToUpperInvariant()
        });
        cmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = isActive });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int)
        {
            Value = updatedBy > 0 ? updatedBy : DBNull.Value
        });

        var rowsAffected = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return rowsAffected > 0;
    }

    public async Task<ZoneDeleteResult> DeleteOrDeactivateAsync(int id, int updatedBy, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Delete");
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int)
        {
            Value = updatedBy > 0 ? updatedBy : DBNull.Value
        });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return new ZoneDeleteResult(
                Found: reader.GetBoolean(reader.GetOrdinal("Found")),
                HardDeleted: reader.GetBoolean(reader.GetOrdinal("HardDeleted")),
                WardsAffected: reader.GetInt32(reader.GetOrdinal("WardsAffected"))
            );
        }

        return new ZoneDeleteResult(Found: false, HardDeleted: false, WardsAffected: 0);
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

    private static ZoneWithCountRecord MapRecord(DbDataReader reader)
    {
        var codeOrd = reader.GetOrdinal("Code");
        return new ZoneWithCountRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("Id")),
            Name = reader.GetString(reader.GetOrdinal("Name")),
            Code = reader.IsDBNull(codeOrd) ? null : reader.GetString(codeOrd),
            IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
            WardCount = reader.GetInt32(reader.GetOrdinal("WardCount")),
            DocumentCount = reader.GetInt32(reader.GetOrdinal("DocumentCount")),
            CreatedAt = ReadDateTimeNullable(reader, "CreatedAt"),
            UpdatedAt = ReadDateTimeNullable(reader, "UpdatedAt")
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
}
