using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for document sub-category CRUD operations directly against [master].[Category].
/// </summary>
public sealed class CategoryRepository : ICategoryRepository
{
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
        const string sql = """
            SELECT
                c.[iCategoryId] AS Id,
                c.[sCategoryName] AS Name,
                c.[sDescription] AS Description,
                CAST(ISNULL(c.[bIsActive], 1) AS BIT) AS IsActive,
                c.[dtCreatedDate] AS CreatedAt,
                c.[dtModifiedDate] AS UpdatedAt,
                c.[iDepartmentId] AS DepartmentId,
                d.[sDepartmentName] AS DepartmentName
            FROM [master].[Category] c
            LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
            WHERE c.[iCategoryId] = @id;
            """;

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
            return MapCategoryRecord(reader);

        return null;
    }

    public async Task<IReadOnlyList<CategoryRecord>> GetAllActiveAsync(CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                c.[iCategoryId] AS Id,
                c.[sCategoryName] AS Name,
                c.[sDescription] AS Description,
                CAST(ISNULL(c.[bIsActive], 1) AS BIT) AS IsActive,
                c.[dtCreatedDate] AS CreatedAt,
                c.[dtModifiedDate] AS UpdatedAt,
                c.[iDepartmentId] AS DepartmentId,
                d.[sDepartmentName] AS DepartmentName
            FROM [master].[Category] c
            LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
            WHERE ISNULL(c.[bIsActive], 1) = 1
              AND (c.[iDepartmentId] IS NULL OR ISNULL(d.[bIsActive], 1) = 1)
            ORDER BY c.[iDepartmentId] ASC, c.[iCategoryId] ASC;
            """;

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);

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

        const string countSql = "SELECT COUNT_BIG(1) FROM [master].[Category];";
        await using var countCmd = new SqlCommand(countSql, (SqlConnection)connection);
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
            return PagedResult<CategoryRecord>.Empty(pagination.Page, pagination.PageSize);

        const string sql = """
            SELECT
                c.[iCategoryId] AS Id,
                c.[sCategoryName] AS Name,
                c.[sDescription] AS Description,
                CAST(ISNULL(c.[bIsActive], 1) AS BIT) AS IsActive,
                c.[dtCreatedDate] AS CreatedAt,
                c.[dtModifiedDate] AS UpdatedAt,
                c.[iDepartmentId] AS DepartmentId,
                d.[sDepartmentName] AS DepartmentName
            FROM [master].[Category] c
            LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
            ORDER BY c.[iDepartmentId] ASC, c.[iCategoryId] ASC
            OFFSET @Offset ROWS FETCH NEXT @Limit ROWS ONLY;
            """;

        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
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
        const string sql = """
            SELECT
                c.[iCategoryId] AS Id,
                c.[sCategoryName] AS Name,
                c.[sDescription] AS Description,
                CAST(ISNULL(c.[bIsActive], 1) AS BIT) AS IsActive,
                c.[dtCreatedDate] AS CreatedAt,
                c.[dtModifiedDate] AS UpdatedAt,
                c.[iDepartmentId] AS DepartmentId,
                d.[sDepartmentName] AS DepartmentName,
                ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
            FROM [master].[Category] c
            LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
            OUTER APPLY (
                SELECT COUNT(*) AS [DocumentCount]
                FROM [dms].[Documents] doc
                WHERE doc.[iCategoryId] = c.[iCategoryId]
                  AND ISNULL(doc.[bIsActive], 1) = 1
                  AND ISNULL(doc.[bIsDeleted], 0) = 0
            ) docCounts
            WHERE (@includeInactive = 1 OR (ISNULL(c.[bIsActive], 1) = 1 AND (c.[iDepartmentId] IS NULL OR ISNULL(d.[bIsActive], 1) = 1)))
              AND (@departmentId IS NULL OR c.[iDepartmentId] = @departmentId)
            ORDER BY c.[iDepartmentId] ASC, c.[iCategoryId] ASC;
            """;

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@includeInactive", SqlDbType.Bit) { Value = includeInactive });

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
        const string sql = """
            SELECT COUNT(1)
            FROM [master].[Category]
            WHERE ISNULL([bIsActive], 1) = 1
              AND LOWER(LTRIM(RTRIM([sCategoryName]))) = LOWER(@name)
              AND ((@departmentId IS NULL AND [iDepartmentId] IS NULL) OR [iDepartmentId] = @departmentId)
              AND (@excludeId IS NULL OR [iCategoryId] <> @excludeId);
            """;

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@excludeId", SqlDbType.Int) { Value = (object?)excludeId ?? DBNull.Value });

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
        const string sql = """
            INSERT INTO [master].[Category]
                ([sCategoryName], [sDescription], [bIsActive], [dtCreatedDate], [dtModifiedDate], [iDepartmentId])
            VALUES
                (@name, @description, 1, SYSDATETIME(), SYSDATETIME(), @departmentId);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """;

        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@description", SqlDbType.NVarChar, -1)
        {
            Value = string.IsNullOrWhiteSpace(description) ? DBNull.Value : description.Trim()
        });
        cmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int)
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
        const string sql = """
            UPDATE [master].[Category]
            SET [sCategoryName]  = @name,
                [sDescription]   = @description,
                [bIsActive]      = @isActive,
                [dtModifiedDate] = SYSDATETIME(),
                [iDepartmentId]  = COALESCE(@departmentId, [iDepartmentId])
            WHERE [iCategoryId] = @id;
            """;

        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@description", SqlDbType.NVarChar, -1)
        {
            Value = string.IsNullOrWhiteSpace(description) ? DBNull.Value : description.Trim()
        });
        cmd.Parameters.Add(new SqlParameter("@isActive", SqlDbType.Bit) { Value = isActive });
        cmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int)
        {
            Value = departmentId is > 0 ? departmentId.Value : DBNull.Value
        });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        var sqlConnection = (SqlConnection)connection;

        const string refCountSql = """
            DECLARE @refs INT = 0;

            IF OBJECT_ID(N'[dms].[Documents]', N'U') IS NOT NULL
                SELECT @refs += COUNT(1) FROM [dms].[Documents] WHERE [iCategoryId] = @id;

            IF OBJECT_ID(N'[dms].[DocumentIndex]', N'U') IS NOT NULL
                SELECT @refs += COUNT(1) FROM [dms].[DocumentIndex] WHERE [iCategoryId] = @id;

            IF OBJECT_ID(N'[master].[DocumentCategoryMetadata]', N'U') IS NOT NULL
                SELECT @refs += COUNT(1) FROM [master].[DocumentCategoryMetadata] WHERE [iCategoryId] = @id;

            IF OBJECT_ID(N'[dms].[RetentionPolicies]', N'U') IS NOT NULL
                SELECT @refs += COUNT(1) FROM [dms].[RetentionPolicies] WHERE [iCategoryId] = @id;

            SELECT @refs;
            """;

        int refCount;
        await using (var refCmd = new SqlCommand(refCountSql, sqlConnection))
        {
            refCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            refCount = Convert.ToInt32(await refCmd.ExecuteScalarAsync(ct));
        }

        if (refCount == 0)
        {
            try
            {
                const string deleteSql = "DELETE FROM [master].[Category] WHERE [iCategoryId] = @id;";
                await using var deleteCmd = new SqlCommand(deleteSql, sqlConnection);
                deleteCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
                var deletedRows = await deleteCmd.ExecuteNonQueryAsync(ct);
                return deletedRows > 0;
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                // Foreign key constraint on another referencing table; fall back to soft deactivation.
            }
        }

        const string deactivateSql = """
            UPDATE [master].[Category]
            SET [bIsActive] = 0,
                [dtModifiedDate] = SYSDATETIME()
            WHERE [iCategoryId] = @id;
            """;

        await using var deactivateCmd = new SqlCommand(deactivateSql, sqlConnection);
        deactivateCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        var rowsAffected = await deactivateCmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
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
