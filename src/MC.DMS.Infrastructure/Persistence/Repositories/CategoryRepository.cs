using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for document sub-category CRUD operations using [master].[sp_Category_CRUD].
/// </summary>
public sealed class CategoryRepository : ICategoryRepository
{
    private const string ProcedureName = "[master].[sp_Category_CRUD]";

    private static readonly string[] DepartmentColors =
    [
        "#1E3A8A", "#2563EB", "#0D9488", "#D97706", "#7C3AED",
        "#059669", "#DC2626", "#0284C7", "#4F46E5", "#B45309"
    ];

    private readonly IDbConnectionFactory _connectionFactory;

    public CategoryRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<CategoryRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetById");
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            return MapCategoryRecord(reader);

        return null;
    }

    public async Task<IReadOnlyList<CategoryRecord>> GetAllActiveAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetAllActive");

        var results = new List<CategoryRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(MapCategoryRecord(reader));
        }

        return results;
    }

    public async Task<PagedResult<CategoryRecord>> GetPagedAsync(PaginationParams pagination, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        await using var countCmd = CreateCommand(connection, "GetCount");
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
            return PagedResult<CategoryRecord>.Empty(pagination.Page, pagination.PageSize);

        await using var cmd = CreateCommand(connection, "GetPaged");
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<CategoryRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            items.Add(MapCategoryRecord(reader));

        return new PagedResult<CategoryRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public Task<IReadOnlyList<CategoryWithCountRecord>> GetAllWithDocumentCountAsync(CancellationToken ct = default)
        => GetAllWithDocumentCountAsync(departmentId: null, includeInactive: false, ct);

    public async Task<IReadOnlyList<CategoryWithCountRecord>> GetAllWithDocumentCountAsync(
        int? departmentId,
        bool includeInactive = false,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "GetAllWithDocumentCount");
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@bIncludeInactive", SqlDbType.Bit) { Value = includeInactive });

        var results = new List<CategoryWithCountRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var deptId = ReadNullableInt(reader, "DepartmentId");
            results.Add(new CategoryWithCountRecord
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                Name = reader.GetString(reader.GetOrdinal("Name")),
                NamePa = null,
                Description = ReadNullableString(reader, "Description"),
                ColorCode = ResolveColorForDepartment(deptId),
                IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
                DocumentCount = reader.GetInt32(reader.GetOrdinal("DocumentCount")),
                DepartmentId = deptId,
                DepartmentName = ReadNullableString(reader, "DepartmentName"),
                CreatedAt = ReadDateTimeOrDefault(reader, "CreatedAt"),
                UpdatedAt = ReadDateTimeOrDefault(reader, "UpdatedAt")
            });
        }

        return results;
    }

    public async Task<bool> ExistsByNameAsync(
        string name,
        int? departmentId,
        int? excludeId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "ExistsByName");
        cmd.Parameters.Add(new SqlParameter("@sCategoryName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iExcludeId", SqlDbType.Int) { Value = (object?)excludeId ?? DBNull.Value });

        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task<int> CreateAsync(
        string name,
        string? namePa,
        string? description,
        string colorCode,
        CancellationToken ct = default,
        int? departmentId = null)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Create");
        cmd.Parameters.Add(new SqlParameter("@sCategoryName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@sDescription", SqlDbType.NVarChar, -1)
        {
            Value = string.IsNullOrWhiteSpace(description) ? DBNull.Value : description.Trim()
        });
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int)
        {
            Value = departmentId is > 0 ? departmentId.Value : DBNull.Value
        });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    public async Task<bool> UpdateAsync(
        int id,
        string name,
        string? namePa,
        string? description,
        string colorCode,
        bool isActive,
        CancellationToken ct = default,
        int? departmentId = null)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Update");
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@sCategoryName", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@sDescription", SqlDbType.NVarChar, -1)
        {
            Value = string.IsNullOrWhiteSpace(description) ? DBNull.Value : description.Trim()
        });
        cmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = isActive });
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int)
        {
            Value = departmentId is > 0 ? departmentId.Value : DBNull.Value
        });

        var rowsAffected = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return rowsAffected > 0;
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = CreateCommand(connection, "Delete");
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = id });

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

    private static CategoryRecord MapCategoryRecord(DbDataReader reader)
    {
        var deptId = ReadNullableInt(reader, "DepartmentId");
        return new CategoryRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("Id")),
            Name = reader.GetString(reader.GetOrdinal("Name")),
            NamePa = null,
            Description = ReadNullableString(reader, "Description"),
            ColorCode = ResolveColorForDepartment(deptId),
            IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
            DepartmentId = deptId,
            DepartmentName = ReadNullableString(reader, "DepartmentName"),
            CreatedAt = ReadDateTimeOrDefault(reader, "CreatedAt"),
            UpdatedAt = ReadDateTimeOrDefault(reader, "UpdatedAt")
        };
    }

    private static string ResolveColorForDepartment(int? departmentId)
    {
        if (departmentId is null or <= 0)
            return "#3B82F6";
        var index = Math.Abs(departmentId.Value - 1) % DepartmentColors.Length;
        return DepartmentColors[index];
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
