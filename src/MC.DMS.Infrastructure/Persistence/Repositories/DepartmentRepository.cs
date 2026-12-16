using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for department (main category) CRUD operations directly against [master].[Department].
/// </summary>
public sealed class DepartmentRepository : IDepartmentRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public DepartmentRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<DepartmentWithCountRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                d.[iDepartmentId] AS Id,
                d.[iZoneId] AS ZoneId,
                z.[sZoneName] AS ZoneName,
                d.[sDepartmentName] AS Name,
                d.[sDepartmentCode] AS Code,
                CAST(ISNULL(d.[bIsActive], 1) AS BIT) AS IsActive,
                d.[dtCreated] AS CreatedAt,
                d.[dtUpdated] AS UpdatedAt,
                ISNULL(catCounts.[CategoryCount], 0) AS CategoryCount,
                ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
            FROM [master].[Department] d
            LEFT JOIN [master].[Zone] z ON d.[iZoneId] = z.[iZoneId]
            OUTER APPLY (
                SELECT COUNT(*) AS [CategoryCount]
                FROM [master].[Category] c
                WHERE c.[iDepartmentId] = d.[iDepartmentId]
                  AND ISNULL(c.[bIsActive], 1) = 1
            ) catCounts
            OUTER APPLY (
                SELECT COUNT(*) AS [DocumentCount]
                FROM [dms].[Documents] doc
                WHERE doc.[iDepartmentId] = d.[iDepartmentId]
                  AND ISNULL(doc.[bIsActive], 1) = 1
                  AND ISNULL(doc.[bIsDeleted], 0) = 0
            ) docCounts
            WHERE d.[iDepartmentId] = @id;
            """;

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapRecord(reader);
        }

        return null;
    }

    public async Task<IReadOnlyList<DepartmentWithCountRecord>> GetAllWithCountsAsync(
        bool includeInactive = false,
        CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                d.[iDepartmentId] AS Id,
                d.[iZoneId] AS ZoneId,
                z.[sZoneName] AS ZoneName,
                d.[sDepartmentName] AS Name,
                d.[sDepartmentCode] AS Code,
                CAST(ISNULL(d.[bIsActive], 1) AS BIT) AS IsActive,
                d.[dtCreated] AS CreatedAt,
                d.[dtUpdated] AS UpdatedAt,
                ISNULL(catCounts.[CategoryCount], 0) AS CategoryCount,
                ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
            FROM [master].[Department] d
            LEFT JOIN [master].[Zone] z ON d.[iZoneId] = z.[iZoneId]
            OUTER APPLY (
                SELECT COUNT(*) AS [CategoryCount]
                FROM [master].[Category] c
                WHERE c.[iDepartmentId] = d.[iDepartmentId]
                  AND ISNULL(c.[bIsActive], 1) = 1
            ) catCounts
            OUTER APPLY (
                SELECT COUNT(*) AS [DocumentCount]
                FROM [dms].[Documents] doc
                WHERE doc.[iDepartmentId] = d.[iDepartmentId]
                  AND ISNULL(doc.[bIsActive], 1) = 1
                  AND ISNULL(doc.[bIsDeleted], 0) = 0
            ) docCounts
            WHERE (@includeInactive = 1 OR ISNULL(d.[bIsActive], 1) = 1)
            ORDER BY d.[iDepartmentId] ASC;
            """;

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@includeInactive", SqlDbType.Bit) { Value = includeInactive });

        var results = new List<DepartmentWithCountRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(MapRecord(reader));
        }

        return results;
    }

    public async Task<bool> ExistsByNameAsync(string name, int? excludeId = null, CancellationToken ct = default)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM [master].[Department]
            WHERE ISNULL([bIsActive], 1) = 1
              AND LOWER(LTRIM(RTRIM([sDepartmentName]))) = LOWER(@name)
              AND (@excludeId IS NULL OR [iDepartmentId] <> @excludeId);
            """;

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@excludeId", SqlDbType.Int) { Value = (object?)excludeId ?? DBNull.Value });

        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task<bool> ExistsByCodeAsync(string code, int? excludeId = null, CancellationToken ct = default)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM [master].[Department]
            WHERE ISNULL([bIsActive], 1) = 1
              AND LOWER(LTRIM(RTRIM(ISNULL([sDepartmentCode], N'')))) = LOWER(@code)
              AND (@excludeId IS NULL OR [iDepartmentId] <> @excludeId);
            """;

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.NVarChar, 50) { Value = code.Trim() });
        cmd.Parameters.Add(new SqlParameter("@excludeId", SqlDbType.Int) { Value = (object?)excludeId ?? DBNull.Value });

        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task<int> CreateAsync(string name, string? code, int? zoneId, int createdBy, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        var sqlConnection = (SqlConnection)connection;

        var resolvedZoneId = await ResolveZoneIdAsync(sqlConnection, zoneId, ct);
        var resolvedCode = await ResolveDepartmentCodeAsync(sqlConnection, code, ct);
        var resolvedUserId = await ResolveAuditUserIdAsync(sqlConnection, createdBy, ct);

        const string insertSql = """
            INSERT INTO [master].[Department]
                ([iZoneId], [sDepartmentName], [sDepartmentCode], [bIsActive], [dtCreated], [dtUpdated], [iCreatedBy], [iUpdatedBy])
            VALUES
                (@zoneId, @name, @code, 1, SYSDATETIME(), SYSDATETIME(), @userId, @userId);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """;

        await using var cmd = new SqlCommand(insertSql, sqlConnection);
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)resolvedZoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.NVarChar, 50) { Value = resolvedCode });
        cmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = (object?)resolvedUserId ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    public async Task<bool> UpdateAsync(
        int id,
        string name,
        string? code,
        int? zoneId,
        bool isActive,
        int updatedBy,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        var sqlConnection = (SqlConnection)connection;
        var resolvedUserId = await ResolveAuditUserIdAsync(sqlConnection, updatedBy, ct);

        const string sql = """
            UPDATE [master].[Department]
            SET [sDepartmentName] = @name,
                [sDepartmentCode] = CASE WHEN @code IS NULL OR LTRIM(RTRIM(@code)) = N'' THEN [sDepartmentCode] ELSE @code END,
                [iZoneId]         = COALESCE(@zoneId, [iZoneId]),
                [bIsActive]       = @isActive,
                [dtUpdated]       = SYSDATETIME(),
                [iUpdatedBy]      = COALESCE(@userId, [iUpdatedBy])
            WHERE [iDepartmentId] = @id;
            """;

        await using var cmd = new SqlCommand(sql, sqlConnection);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = name.Trim() });
        cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.NVarChar, 50)
        {
            Value = string.IsNullOrWhiteSpace(code) ? DBNull.Value : code.Trim().ToUpperInvariant()
        });
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int)
        {
            Value = zoneId is > 0 ? zoneId.Value : DBNull.Value
        });
        cmd.Parameters.Add(new SqlParameter("@isActive", SqlDbType.Bit) { Value = isActive });
        cmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = (object?)resolvedUserId ?? DBNull.Value });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<DepartmentDeleteResult> DeleteOrDeactivateAsync(int id, int updatedBy, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        var sqlConnection = (SqlConnection)connection;
        var resolvedUserId = await ResolveAuditUserIdAsync(sqlConnection, updatedBy, ct);

        await using var tx = (SqlTransaction)await sqlConnection.BeginTransactionAsync(ct);

        const string existsSql = "SELECT COUNT(1) FROM [master].[Department] WHERE [iDepartmentId] = @id;";
        await using (var existsCmd = new SqlCommand(existsSql, sqlConnection, tx))
        {
            existsCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            if (Convert.ToInt32(await existsCmd.ExecuteScalarAsync(ct)) == 0)
            {
                await tx.RollbackAsync(ct);
                return new DepartmentDeleteResult(Found: false, HardDeleted: false, CategoriesAffected: 0);
            }
        }

        const string refCountSql = """
            DECLARE @refs INT = 0;

            IF OBJECT_ID(N'[dms].[Documents]', N'U') IS NOT NULL
            BEGIN
                SELECT @refs += COUNT(1)
                FROM [dms].[Documents] d
                WHERE d.[iDepartmentId] = @id
                   OR d.[iCategoryId] IN (SELECT [iCategoryId] FROM [master].[Category] WHERE [iDepartmentId] = @id);
            END

            IF OBJECT_ID(N'[dms].[DocumentIndex]', N'U') IS NOT NULL
            BEGIN
                SELECT @refs += COUNT(1)
                FROM [dms].[DocumentIndex] idx
                WHERE idx.[iDepartmentId] = @id
                   OR idx.[iCategoryId] IN (SELECT [iCategoryId] FROM [master].[Category] WHERE [iDepartmentId] = @id);
            END

            IF OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
            BEGIN
                SELECT @refs += COUNT(1)
                FROM [master].[User] u
                WHERE u.[iDepartmentId] = @id;
            END

            IF OBJECT_ID(N'[master].[DocumentCategoryMetadata]', N'U') IS NOT NULL
            BEGIN
                SELECT @refs += COUNT(1)
                FROM [master].[DocumentCategoryMetadata] cm
                WHERE cm.[iCategoryId] IN (SELECT [iCategoryId] FROM [master].[Category] WHERE [iDepartmentId] = @id);
            END

            IF OBJECT_ID(N'[dms].[RetentionPolicies]', N'U') IS NOT NULL
            BEGIN
                SELECT @refs += COUNT(1)
                FROM [dms].[RetentionPolicies] rp
                WHERE rp.[iCategoryId] IN (SELECT [iCategoryId] FROM [master].[Category] WHERE [iDepartmentId] = @id);
            END

            SELECT @refs;
            """;

        int refCount;
        await using (var refCmd = new SqlCommand(refCountSql, sqlConnection, tx))
        {
            refCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            refCount = Convert.ToInt32(await refCmd.ExecuteScalarAsync(ct));
        }

        if (refCount == 0)
        {
            const string savepointSql = "SAVE TRANSACTION before_dept_hard_delete;";
            await using (var spCmd = new SqlCommand(savepointSql, sqlConnection, tx))
            {
                await spCmd.ExecuteNonQueryAsync(ct);
            }

            try
            {
                int categoriesDeleted;
                const string deleteCatsSql = "DELETE FROM [master].[Category] WHERE [iDepartmentId] = @id;";
                await using (var delCatsCmd = new SqlCommand(deleteCatsSql, sqlConnection, tx))
                {
                    delCatsCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
                    categoriesDeleted = await delCatsCmd.ExecuteNonQueryAsync(ct);
                }

                const string deleteDeptSql = "DELETE FROM [master].[Department] WHERE [iDepartmentId] = @id;";
                await using (var delDeptCmd = new SqlCommand(deleteDeptSql, sqlConnection, tx))
                {
                    delDeptCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
                    await delDeptCmd.ExecuteNonQueryAsync(ct);
                }

                await tx.CommitAsync(ct);
                return new DepartmentDeleteResult(Found: true, HardDeleted: true, CategoriesAffected: categoriesDeleted);
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                const string rollbackSavepointSql = "ROLLBACK TRANSACTION before_dept_hard_delete;";
                await using var rbCmd = new SqlCommand(rollbackSavepointSql, sqlConnection, tx);
                await rbCmd.ExecuteNonQueryAsync(ct);
            }
        }

        int categoriesDeactivated;
        const string deactivateCatsSql = """
            UPDATE [master].[Category]
            SET [bIsActive] = 0,
                [dtModifiedDate] = SYSDATETIME()
            WHERE [iDepartmentId] = @id
              AND ISNULL([bIsActive], 1) = 1;
            """;
        await using (var deactCatsCmd = new SqlCommand(deactivateCatsSql, sqlConnection, tx))
        {
            deactCatsCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            categoriesDeactivated = await deactCatsCmd.ExecuteNonQueryAsync(ct);
        }

        const string deactivateDeptSql = """
            UPDATE [master].[Department]
            SET [bIsActive] = 0,
                [dtUpdated] = SYSDATETIME(),
                [iUpdatedBy] = COALESCE(@userId, [iUpdatedBy])
            WHERE [iDepartmentId] = @id;
            """;
        await using (var deactDeptCmd = new SqlCommand(deactivateDeptSql, sqlConnection, tx))
        {
            deactDeptCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            deactDeptCmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = (object?)resolvedUserId ?? DBNull.Value });
            await deactDeptCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new DepartmentDeleteResult(Found: true, HardDeleted: false, CategoriesAffected: categoriesDeactivated);
    }

    private static async Task<int?> ResolveZoneIdAsync(SqlConnection connection, int? requestedZoneId, CancellationToken ct)
    {
        if (requestedZoneId is > 0)
            return requestedZoneId.Value;

        const string sql = """
            DECLARE @zoneId INT = NULL;
            IF OBJECT_ID(N'[master].[Zone]', N'U') IS NOT NULL
                SELECT TOP (1) @zoneId = [iZoneId] FROM [master].[Zone] ORDER BY [iZoneId];

            IF @zoneId IS NULL
            BEGIN
                DECLARE @isNullable BIT = (
                    SELECT [is_nullable]
                    FROM sys.columns
                    WHERE [object_id] = OBJECT_ID(N'[master].[Department]')
                      AND [name] = N'iZoneId'
                );
                IF @isNullable = 0 SET @zoneId = 1;
            END

            SELECT @zoneId;
            """;

        await using var cmd = new SqlCommand(sql, connection);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null || result == DBNull.Value ? null : Convert.ToInt32(result);
    }

    private static async Task<string> ResolveDepartmentCodeAsync(SqlConnection connection, string? requestedCode, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(requestedCode))
            return requestedCode.Trim().ToUpperInvariant();

        const string nextIdSql = "SELECT ISNULL(MAX([iDepartmentId]), 0) + 1 FROM [master].[Department];";
        await using var cmd = new SqlCommand(nextIdSql, connection);
        var nextNum = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));

        for (int attempt = 0; attempt < 25; attempt++)
        {
            var candidate = $"CAT-{(nextNum + attempt):D2}";
            if (candidate.Length > 10)
            {
                candidate = $"D{nextNum + attempt}";
            }

            const string existsSql = "SELECT COUNT(1) FROM [master].[Department] WHERE [sDepartmentCode] = @code;";
            await using var checkCmd = new SqlCommand(existsSql, connection);
            checkCmd.Parameters.Add(new SqlParameter("@code", SqlDbType.NVarChar, 50) { Value = candidate });
            if (Convert.ToInt32(await checkCmd.ExecuteScalarAsync(ct)) == 0)
            {
                return candidate;
            }
        }

        return $"D{DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 100000000}";
    }

    private static async Task<int?> ResolveAuditUserIdAsync(SqlConnection connection, int userId, CancellationToken ct)
    {
        if (userId > 0)
            return userId;

        const string sql = """
            DECLARE @uid INT = NULL;
            DECLARE @isNullable BIT = (
                SELECT [is_nullable]
                FROM sys.columns
                WHERE [object_id] = OBJECT_ID(N'[master].[Department]')
                  AND [name] = N'iCreatedBy'
            );
            IF @isNullable = 0 AND OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
                SELECT TOP (1) @uid = [iUserId] FROM [master].[User] ORDER BY [iUserId];
            SELECT @uid;
            """;

        await using var cmd = new SqlCommand(sql, connection);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null || result == DBNull.Value ? null : Convert.ToInt32(result);
    }

    private static DepartmentWithCountRecord MapRecord(DbDataReader reader)
    {
        var zoneIdOrd = reader.GetOrdinal("ZoneId");
        var zoneNameOrd = reader.GetOrdinal("ZoneName");
        var codeOrd = reader.GetOrdinal("Code");

        return new DepartmentWithCountRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("Id")),
            ZoneId = reader.IsDBNull(zoneIdOrd) ? null : reader.GetInt32(zoneIdOrd),
            ZoneName = reader.IsDBNull(zoneNameOrd) ? null : reader.GetString(zoneNameOrd),
            Name = reader.GetString(reader.GetOrdinal("Name")),
            Code = reader.IsDBNull(codeOrd) ? null : reader.GetString(codeOrd),
            IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
            CategoryCount = reader.GetInt32(reader.GetOrdinal("CategoryCount")),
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
