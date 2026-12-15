using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Entities;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// ADO.NET implementation of IUserRepository for MS SQL Server.
/// Uses stored procedures to eliminate inline queries.
/// </summary>
public sealed class UserRepository : IUserRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public UserRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<UserRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[master].[sp_GetUsers]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "getUsers" });
        cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@sUserName", SqlDbType.NVarChar, 100) { Value = DBNull.Value });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapUserRecord(reader);
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<UserRecord?> GetByUsernameAsync(string username, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[master].[sp_GetUsers]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "getUsers" });
        cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sUserName", SqlDbType.NVarChar, 100) { Value = username.Trim() });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapUserRecord(reader);
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<UserRecord?> GetByUsernameOrEmailAsync(string identifier, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(identifier))
            return null;

        var trimmed = identifier.Trim();
        var user = await GetByUsernameAsync(trimmed, ct);
        if (user is not null)
            return user;

        // Fallback: search by email using stored procedure
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[master].[sp_UserGetByEmail]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@sEmail", SqlDbType.NVarChar, 256) { Value = trimmed });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapUserRecord(reader);
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<PagedResult<UserRecord>> GetPagedAsync(
        PaginationParams pagination, UserFilterParams? filter = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // 1. Get total count
        await using var countCmd = new SqlCommand("[master].[sp_GetUsers]", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "userCountPaged" });
        countCmd.Parameters.Add(new SqlParameter("@izoneId", SqlDbType.Int) { Value = (object?)filter?.ZoneId ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)filter?.DepartmentId ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@iRoleId", SqlDbType.Int) { Value = (object?)filter?.RoleId ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = (object?)filter?.IsActive ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.VarChar, 50) { Value = !string.IsNullOrWhiteSpace(filter?.SearchText) ? filter.SearchText.Trim() : DBNull.Value });

        var totalCount = (int)(await countCmd.ExecuteScalarAsync(ct) ?? 0);

        if (totalCount == 0)
        {
            return new PagedResult<UserRecord>(Array.Empty<UserRecord>(), totalCount, pagination.Page, pagination.PageSize);
        }

        // 2. Get data
        var offset = (pagination.Page - 1) * pagination.PageSize;
        await using var dataCmd = new SqlCommand("[master].[sp_GetUsers]", (SqlConnection)connection);
        dataCmd.CommandType = CommandType.StoredProcedure;
        
        dataCmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "userGetPaged" });
        dataCmd.Parameters.Add(new SqlParameter("@izoneId", SqlDbType.Int) { Value = (object?)filter?.ZoneId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)filter?.DepartmentId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@iRoleId", SqlDbType.Int) { Value = (object?)filter?.RoleId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = (object?)filter?.IsActive ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.VarChar, 50) { Value = !string.IsNullOrWhiteSpace(filter?.SearchText) ? filter.SearchText.Trim() : DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = offset });
        dataCmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });

        var results = new List<UserRecord>();
        await using var reader = await dataCmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(MapUserRecord(reader));
        }

        return new PagedResult<UserRecord>(results, totalCount, pagination.Page, pagination.PageSize);
    }

    /// <inheritdoc />
    public async Task<int> CreateAsync(CreateUserParams user, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[master].[sp_UserInsert]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@sUserName", SqlDbType.NVarChar, 100) { Value = user.Username });
        cmd.Parameters.Add(new SqlParameter("@sEmail", SqlDbType.NVarChar, 256) { Value = user.Email });
        cmd.Parameters.Add(new SqlParameter("@sPhone", SqlDbType.NVarChar, 20) { Value = (object?)user.Phone ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sWhatsappNumber", SqlDbType.NVarChar, 20) { Value = (object?)user.WhatsappNumber ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sPasswordHash", SqlDbType.NVarChar, 500) { Value = user.PasswordHash });
        cmd.Parameters.Add(new SqlParameter("@sPasswordSalt", SqlDbType.NVarChar, 500) { Value = user.PasswordSalt });
        cmd.Parameters.Add(new SqlParameter("@iRoleId", SqlDbType.Int) { Value = user.RoleId });
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)user.DepartmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)user.ZoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sFullName", SqlDbType.NVarChar, 200) { Value = user.FullName });
        cmd.Parameters.Add(new SqlParameter("@sAvatarUrl", SqlDbType.NVarChar, 500) { Value = (object?)user.AvatarUrl ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sLanguagePreference", SqlDbType.NVarChar, 10) { Value = user.LanguagePreference });
        cmd.Parameters.Add(new SqlParameter("@dtPasswordExpiresAt", SqlDbType.DateTime2) { Value = (object?)user.PasswordExpiresAt ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    /// <inheritdoc />
    public async Task<bool> UpdateAsync(int id, UpdateUserParams user, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_user_update", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@email", SqlDbType.NVarChar, 256) { Value = user.Email });
        cmd.Parameters.Add(new SqlParameter("@phone", SqlDbType.NVarChar, 20) { Value = (object?)user.Phone ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@whatsappNumber", SqlDbType.NVarChar, 20) { Value = (object?)user.WhatsappNumber ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@roleId", SqlDbType.Int) { Value = user.RoleId });
        cmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int) { Value = user.DepartmentId });
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = user.ZoneId });
        cmd.Parameters.Add(new SqlParameter("@fullName", SqlDbType.NVarChar, 200) { Value = user.FullName });
        cmd.Parameters.Add(new SqlParameter("@avatarUrl", SqlDbType.NVarChar, 500) { Value = (object?)user.AvatarUrl ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@languagePreference", SqlDbType.NVarChar, 10) { Value = user.LanguagePreference });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    /// <inheritdoc />
    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("[master].[sp_UserDeactivate]", (SqlConnection)connection);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = id });

            var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
            return rowsAffected > 0;
        }
        catch (SqlException)
        {
            await using var fallbackCmd = new SqlCommand("sp_user_deactivate", (SqlConnection)connection);
            fallbackCmd.CommandType = CommandType.StoredProcedure;
            fallbackCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

            var rowsAffected = await fallbackCmd.ExecuteNonQueryAsync(ct);
            return rowsAffected > 0;
        }
    }

    /// <inheritdoc />
    public async Task<bool> UpdateFailedLoginAttemptsAsync(int id, int attempts, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("sp_user_update_failed_login_attempts", (SqlConnection)connection);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = id });
            cmd.Parameters.Add(new SqlParameter("@attempts", SqlDbType.Int) { Value = attempts });

            var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
            return rowsAffected > 0;
        }
        catch (SqlException)
        {
            await using var fallbackCmd = new SqlCommand(@"
                UPDATE [master].[User]
                SET iFailedLoginAttempts = @attempts, dtUpdated = GETUTCDATE()
                WHERE iUserId = @id", (SqlConnection)connection);
            fallbackCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            fallbackCmd.Parameters.Add(new SqlParameter("@attempts", SqlDbType.Int) { Value = attempts });
            return await fallbackCmd.ExecuteNonQueryAsync(ct) > 0;
        }
    }

    /// <inheritdoc />
    public async Task<bool> LockAccountAsync(int id, DateTime lockedUntil, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("sp_user_lock_account", (SqlConnection)connection);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = id });
            cmd.Parameters.Add(new SqlParameter("@lockedUntil", SqlDbType.DateTime2) { Value = lockedUntil });

            var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
            return rowsAffected > 0;
        }
        catch (SqlException)
        {
            await using var fallbackCmd = new SqlCommand(@"
                UPDATE [master].[User]
                SET bIsLocked = 1, dtLockedUntil = @lockedUntil, dtUpdated = GETUTCDATE()
                WHERE iUserId = @id", (SqlConnection)connection);
            fallbackCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            fallbackCmd.Parameters.Add(new SqlParameter("@lockedUntil", SqlDbType.DateTime2) { Value = lockedUntil });
            return await fallbackCmd.ExecuteNonQueryAsync(ct) > 0;
        }
    }

    /// <inheritdoc />
    public async Task<bool> UnlockAccountAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("sp_user_unlock_account", (SqlConnection)connection);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = id });

            var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
            return rowsAffected > 0;
        }
        catch (SqlException)
        {
            await using var fallbackCmd = new SqlCommand(@"
                UPDATE [master].[User]
                SET bIsLocked = 0, dtLockedUntil = NULL, iFailedLoginAttempts = 0, dtUpdated = GETUTCDATE()
                WHERE iUserId = @id", (SqlConnection)connection);
            fallbackCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            return await fallbackCmd.ExecuteNonQueryAsync(ct) > 0;
        }
    }

    /// <inheritdoc />
    public async Task<bool> UpdatePasswordAsync(
        int id,
        string passwordHash,
        string passwordSalt,
        DateTime passwordExpiresAt,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("sp_user_update_password", (SqlConnection)connection);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = id });
            cmd.Parameters.Add(new SqlParameter("@passwordHash", SqlDbType.NVarChar, 500) { Value = passwordHash });
            cmd.Parameters.Add(new SqlParameter("@passwordSalt", SqlDbType.NVarChar, 500) { Value = passwordSalt });
            cmd.Parameters.Add(new SqlParameter("@passwordExpiresAt", SqlDbType.DateTime2) { Value = passwordExpiresAt });

            var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
            return rowsAffected > 0;
        }
        catch (SqlException)
        {
            await using var fallbackCmd = new SqlCommand(@"
                UPDATE [master].[User]
                SET sPasswordHash = @passwordHash,
                    sPasswordSalt = @passwordSalt,
                    dtPasswordExpiresAt = @passwordExpiresAt,
                    dtUpdated = GETUTCDATE()
                WHERE iUserId = @id", (SqlConnection)connection);
            fallbackCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            fallbackCmd.Parameters.Add(new SqlParameter("@passwordHash", SqlDbType.NVarChar, 500) { Value = passwordHash });
            fallbackCmd.Parameters.Add(new SqlParameter("@passwordSalt", SqlDbType.NVarChar, 500) { Value = passwordSalt });
            fallbackCmd.Parameters.Add(new SqlParameter("@passwordExpiresAt", SqlDbType.DateTime2) { Value = passwordExpiresAt });
            return await fallbackCmd.ExecuteNonQueryAsync(ct) > 0;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<UserReportEntry>> GetAllForReportAsync(
        int? zoneId = null,
        int? departmentId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        var results = new List<UserReportEntry>();

        try
        {
            await using var cmd = new SqlCommand("sp_user_get_all_for_report", (SqlConnection)connection);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var deptOrdinal = reader.GetOrdinal("department_name");
                var zoneOrdinal = reader.GetOrdinal("zone_name");
                results.Add(new UserReportEntry
                {
                    Id = reader.GetInt32(reader.GetOrdinal("uid")),
                    FullName = reader.GetString(reader.GetOrdinal("sfull_name")),
                    DepartmentName = reader.IsDBNull(deptOrdinal) ? null : reader.GetString(deptOrdinal),
                    ZoneName = reader.IsDBNull(zoneOrdinal) ? null : reader.GetString(zoneOrdinal)
                });
            }
        }
        catch
        {
            // Fall back to direct query
        }

        if (results.Count == 0)
        {
            try
            {
                await using var fallbackCmd = new SqlCommand(@"
                    SELECT 
                        u.iUserId AS uid, 
                        u.sFullName AS sfull_name, 
                        d.sDepartmentName AS department_name, 
                        z.sZoneName AS zone_name
                    FROM [master].[User] u
                    LEFT JOIN [master].[Department] d ON u.iDepartmentId = d.iDepartmentId
                    LEFT JOIN [master].[Zone] z ON u.iZoneId = z.iZoneId
                    WHERE (@zoneId IS NULL OR u.iZoneId = @zoneId)
                      AND (@departmentId IS NULL OR u.iDepartmentId = @departmentId)
                    ORDER BY u.sFullName ASC", (SqlConnection)connection);
                fallbackCmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
                fallbackCmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });

                await using var fbReader = await fallbackCmd.ExecuteReaderAsync(ct);
                while (await fbReader.ReadAsync(ct))
                {
                    var deptOrdinal = fbReader.GetOrdinal("department_name");
                    var zoneOrdinal = fbReader.GetOrdinal("zone_name");
                    results.Add(new UserReportEntry
                    {
                        Id = fbReader.GetInt32(fbReader.GetOrdinal("uid")),
                        FullName = fbReader.GetString(fbReader.GetOrdinal("sfull_name")),
                        DepartmentName = fbReader.IsDBNull(deptOrdinal) ? null : fbReader.GetString(deptOrdinal),
                        ZoneName = fbReader.IsDBNull(zoneOrdinal) ? null : fbReader.GetString(zoneOrdinal)
                    });
                }
            }
            catch
            {
                // Graceful fallback
            }
        }

        return results;
    }

    #region Private Helpers

    private static UserRecord MapUserRecord(DbDataReader reader)
    {
        var hashOrdinal = GetOptionalOrdinal(reader, "sPasswordHash");
        var saltOrdinal = GetOptionalOrdinal(reader, "sPasswordSalt");
        var phoneOrdinal = GetOptionalOrdinal(reader, "sPhone");
        var whatsappOrdinal = GetOptionalOrdinal(reader, "sWhatsappNumber");
        var avatarOrdinal = GetOptionalOrdinal(reader, "sAvatarUrl");
        var lockedUntilOrdinal = GetOptionalOrdinal(reader, "dtLockedUntil");
        var pwdExpiresOrdinal = GetOptionalOrdinal(reader, "dtPasswordExpiresAt");
        var lastLoginOrdinal = GetOptionalOrdinal(reader, "dtLastLogin");
        var deptOrdinal = GetOptionalOrdinal(reader, "iDepartmentId");
        var zoneOrdinal = GetOptionalOrdinal(reader, "iZoneId");
        var roleNameOrdinal = GetOptionalOrdinal(reader, "sRoleName");
        var deptNameOrdinal = GetOptionalOrdinal(reader, "sDepartmentName");
        var zoneNameOrdinal = GetOptionalOrdinal(reader, "sZoneName");

        var roleName = roleNameOrdinal.HasValue && !reader.IsDBNull(roleNameOrdinal.Value) ? reader.GetString(roleNameOrdinal.Value) : null;
        var deptName = deptNameOrdinal.HasValue && !reader.IsDBNull(deptNameOrdinal.Value) ? reader.GetString(deptNameOrdinal.Value) : null;
        var zoneName = zoneNameOrdinal.HasValue && !reader.IsDBNull(zoneNameOrdinal.Value) ? reader.GetString(zoneNameOrdinal.Value) : null;

        return new UserRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("iUserId")),
            Username = reader.GetString(reader.GetOrdinal("sUserName")),
            Email = reader.GetString(reader.GetOrdinal("sEmail")),
            Phone = phoneOrdinal.HasValue && !reader.IsDBNull(phoneOrdinal.Value) ? reader.GetString(phoneOrdinal.Value) : null,
            WhatsappNumber = whatsappOrdinal.HasValue && !reader.IsDBNull(whatsappOrdinal.Value) ? reader.GetString(whatsappOrdinal.Value) : null,
            PasswordHash = hashOrdinal.HasValue && !reader.IsDBNull(hashOrdinal.Value) ? reader.GetString(hashOrdinal.Value) : string.Empty,
            PasswordSalt = saltOrdinal.HasValue && !reader.IsDBNull(saltOrdinal.Value) ? reader.GetString(saltOrdinal.Value) : string.Empty,
            RoleId = reader.GetInt32(reader.GetOrdinal("iRoleId")),
            RoleName = roleName,
            Role = roleName,
            DepartmentId = deptOrdinal.HasValue && !reader.IsDBNull(deptOrdinal.Value) ? reader.GetInt32(deptOrdinal.Value) : null,
            DepartmentName = deptName,
            ZoneId = zoneOrdinal.HasValue && !reader.IsDBNull(zoneOrdinal.Value) ? reader.GetInt32(zoneOrdinal.Value) : null,
            ZoneName = zoneName,
            FullName = reader.GetString(reader.GetOrdinal("sFullName")),
            AvatarUrl = avatarOrdinal.HasValue && !reader.IsDBNull(avatarOrdinal.Value) ? reader.GetString(avatarOrdinal.Value) : null,
            LanguagePreference = reader.GetString(reader.GetOrdinal("sLanguagePreference")),
            IsActive = reader.GetBoolean(reader.GetOrdinal("bIsActive")),
            IsLocked = reader.GetBoolean(reader.GetOrdinal("bIsLocked")),
            LockedUntil = lockedUntilOrdinal.HasValue && !reader.IsDBNull(lockedUntilOrdinal.Value) ? reader.GetDateTime(lockedUntilOrdinal.Value) : null,
            FailedLoginAttempts = reader.GetInt32(reader.GetOrdinal("iFailedLoginAttempts")),
            PasswordExpiresAt = pwdExpiresOrdinal.HasValue && !reader.IsDBNull(pwdExpiresOrdinal.Value) ? reader.GetDateTime(pwdExpiresOrdinal.Value) : null,
            LastLoginAt = lastLoginOrdinal.HasValue && !reader.IsDBNull(lastLoginOrdinal.Value) ? reader.GetDateTime(lastLoginOrdinal.Value) : null
        };
    }

    private static int? GetOptionalOrdinal(DbDataReader reader, string columnName)
    {
        for (int i = 0; i < reader.FieldCount; i++)
        {
            if (string.Equals(reader.GetName(i), columnName, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return null;
    }

    private static List<(string Name, object Value, SqlDbType? DbType)> BuildSpParameters(UserFilterParams? filter)
    {
        var parameters = new List<(string Name, object Value, SqlDbType? DbType)>();

        parameters.Add(("@zoneId", (object?)filter?.ZoneId ?? DBNull.Value, SqlDbType.Int));
        parameters.Add(("@departmentId", (object?)filter?.DepartmentId ?? DBNull.Value, SqlDbType.Int));
        parameters.Add(("@roleId", (object?)filter?.RoleId ?? DBNull.Value, SqlDbType.Int));
        parameters.Add(("@isActive", (object?)filter?.IsActive ?? DBNull.Value, SqlDbType.Bit));
        parameters.Add(("@searchText", !string.IsNullOrWhiteSpace(filter?.SearchText) ? $"%{filter.SearchText}%" : DBNull.Value, SqlDbType.NVarChar));

        return parameters;
    }

    private static void AddParameters(SqlCommand cmd, List<(string Name, object Value, SqlDbType? DbType)> parameters)
    {
        foreach (var (name, value, dbType) in parameters)
        {
            if (dbType.HasValue)
            {
                cmd.Parameters.Add(new SqlParameter(name, dbType.Value) { Value = value });
            }
            else
            {
                cmd.Parameters.AddWithValue(name, value);
            }
        }
    }

    #endregion
}
