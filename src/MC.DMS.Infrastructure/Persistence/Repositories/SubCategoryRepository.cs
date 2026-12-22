using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for document sub-category CRUD operations using [master].[sp_SubCategory_CRUD].
/// </summary>
public sealed class SubCategoryRepository : ISubCategoryRepository
{
    private const string ProcedureName = "[master].[sp_SubCategory_CRUD]";
    private readonly IDbConnectionFactory _connectionFactory;

    public SubCategoryRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<SubCategoryRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetById");
        cmd.Parameters.Add(new SqlParameter("@iSubCategoryId", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            return MapRecord(reader);

        return null;
    }

    public async Task<IReadOnlyList<SubCategoryRecord>> GetAllActiveAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetAllActive");

        var results = new List<SubCategoryRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            results.Add(MapRecord(reader));

        return results;
    }

    public async Task<IReadOnlyList<SubCategoryWithCountRecord>> GetAllWithDocumentCountAsync(
        int? categoryId = null,
        int? departmentId = null,
        bool includeInactive = false,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetAllWithDocumentCount");
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@bIncludeInactive", SqlDbType.Bit) { Value = includeInactive });

        var results = new List<SubCategoryWithCountRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new SubCategoryWithCountRecord
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                Name = reader.GetString(reader.GetOrdinal("Name")),
                Description = ReadNullableString(reader, "Description"),
                IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
                DocumentCount = reader.GetInt32(reader.GetOrdinal("DocumentCount")),
                CategoryId = reader.GetInt32(reader.GetOrdinal("CategoryId")),
                CategoryName = ReadNullableString(reader, "CategoryName"),
                DepartmentId = ReadNullableInt(reader, "DepartmentId"),
                DepartmentName = ReadNullableString(reader, "DepartmentName"),
                CreatedAt = ReadDateTimeOrDefault(reader, "CreatedAt"),
                UpdatedAt = ReadDateTimeOrDefault(reader, "UpdatedAt")
            });
        }

        return results;
    }

    public async Task<bool> ExistsByNameAsync(int categoryId, string name, int? excludeId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "ExistsByName");
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = categoryId });
        cmd.Parameters.Add(new SqlParameter("@sSubCategoryName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@iExcludeId", SqlDbType.Int) { Value = (object?)excludeId ?? DBNull.Value });

        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task<int> CreateAsync(int categoryId, string name, string? description, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Create");
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = categoryId });
        cmd.Parameters.Add(new SqlParameter("@sSubCategoryName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@sDescription", SqlDbType.NVarChar, -1)
        {
            Value = string.IsNullOrWhiteSpace(description) ? DBNull.Value : description.Trim()
        });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    public async Task<bool> UpdateAsync(int id, string name, string? description, bool isActive, int? categoryId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Update");
        cmd.Parameters.Add(new SqlParameter("@iSubCategoryId", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@sSubCategoryName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@sDescription", SqlDbType.NVarChar, -1)
        {
            Value = string.IsNullOrWhiteSpace(description) ? DBNull.Value : description.Trim()
        });
        cmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = isActive });
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int)
        {
            Value = categoryId is > 0 ? categoryId.Value : DBNull.Value
        });

        var rowsAffected = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return rowsAffected > 0;
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Delete");
        cmd.Parameters.Add(new SqlParameter("@iSubCategoryId", SqlDbType.Int) { Value = id });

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

    private static SubCategoryRecord MapRecord(DbDataReader reader)
    {
        return new SubCategoryRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("Id")),
            Name = reader.GetString(reader.GetOrdinal("Name")),
            Description = ReadNullableString(reader, "Description"),
            IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
            CategoryId = reader.GetInt32(reader.GetOrdinal("CategoryId")),
            CategoryName = ReadNullableString(reader, "CategoryName"),
            DepartmentId = ReadNullableInt(reader, "DepartmentId"),
            DepartmentName = ReadNullableString(reader, "DepartmentName"),
            CreatedAt = ReadDateTimeOrDefault(reader, "CreatedAt"),
            UpdatedAt = ReadDateTimeOrDefault(reader, "UpdatedAt")
        };
    }

    private static int? ReadNullableInt(DbDataReader reader, string columnName)
    {
        var ord = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ord) ? null : reader.GetInt32(ord);
    }

    private static string? ReadNullableString(DbDataReader reader, string columnName)
    {
        var ord = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ord) ? null : reader.GetString(ord);
    }

    private static DateTime ReadDateTimeOrDefault(DbDataReader reader, string columnName)
    {
        var ord = reader.GetOrdinal(columnName);
        if (reader.IsDBNull(ord)) return DateTime.UtcNow;
        var val = reader.GetValue(ord);
        return val switch
        {
            DateTime dt => dt,
            DateTimeOffset dto => dto.LocalDateTime,
            _ => Convert.ToDateTime(val)
        };
    }
}
