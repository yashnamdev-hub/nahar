using System.Data;
using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

public sealed class MasterRepository : IMasterRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public MasterRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<MasterDataRecord>> GetMasterDataAsync(string mode, int? id = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        var results = new List<MasterDataRecord>();
        var normalizedMode = mode.Trim().ToLowerInvariant();

        // Direct parameterized queries for Department and Category ensure department scoping
        // and immediate consistency with CRUD operations in [master].[Department] and [master].[Category].
        if (normalizedMode is "getdepartments" or "departments" or "department")
        {
            const string deptSql = """
                SELECT [iDepartmentId], [sDepartmentName], [iZoneId]
                FROM [master].[Department]
                WHERE ISNULL([bIsActive], 1) = 1
                  AND (@id IS NULL OR [iZoneId] = @id)
                ORDER BY [iDepartmentId] ASC;
                """;

            await using var deptCmd = new SqlCommand(deptSql, (SqlConnection)connection);
            deptCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value });
            await using var deptReader = await deptCmd.ExecuteReaderAsync(ct);
            while (await deptReader.ReadAsync(ct))
            {
                int? zoneId = deptReader.FieldCount > 2 && !deptReader.IsDBNull(2) ? deptReader.GetInt32(2) : null;
                results.Add(new MasterDataRecord(
                    Id: deptReader.GetInt32(0),
                    Name: deptReader.GetString(1),
                    ZoneId: zoneId
                ));
            }

            return results;
        }

        if (normalizedMode is "category" or "getcategories" or "categories")
        {
            const string catSql = """
                SELECT c.[iCategoryId], c.[sCategoryName], c.[iDepartmentId]
                FROM [master].[Category] c
                LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
                WHERE ISNULL(c.[bIsActive], 1) = 1
                  AND (c.[iDepartmentId] IS NULL OR ISNULL(d.[bIsActive], 1) = 1)
                  AND (@id IS NULL OR c.[iDepartmentId] = @id)
                ORDER BY c.[iDepartmentId] ASC, c.[iCategoryId] ASC;
                """;

            await using var catCmd = new SqlCommand(catSql, (SqlConnection)connection);
            catCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value });
            await using var catReader = await catCmd.ExecuteReaderAsync(ct);
            while (await catReader.ReadAsync(ct))
            {
                int? deptId = catReader.FieldCount > 2 && !catReader.IsDBNull(2) ? catReader.GetInt32(2) : null;
                results.Add(new MasterDataRecord(
                    Id: catReader.GetInt32(0),
                    Name: catReader.GetString(1),
                    ZoneId: null,
                    DepartmentId: deptId
                ));
            }

            return results;
        }

        try
        {
            await using var cmd = new SqlCommand("[master].[SP_Form_Data]", (SqlConnection)connection);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@sMode", SqlDbType.VarChar, 50) { Value = mode });
            cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value });

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                if (normalizedMode is "category" or "getcategories")
                {
                    int catId;
                    string catName;
                    int? deptId = null;

                    // SP_Form_Data Category returns: d.iDepartmentId (col 0), c.iCategoryId (col 1), c.sCategoryName (col 2)
                    if (reader.FieldCount >= 3 && reader.GetName(0).Equals("iDepartmentId", StringComparison.OrdinalIgnoreCase))
                    {
                        deptId = reader.GetInt32(0);
                        catId = reader.GetInt32(1);
                        catName = reader.GetString(2);
                    }
                    else if (reader.FieldCount >= 3 && reader.GetName(2).Equals("iDepartmentId", StringComparison.OrdinalIgnoreCase))
                    {
                        catId = reader.GetInt32(0);
                        catName = reader.GetString(1);
                        deptId = reader.GetInt32(2);
                    }
                    else if (reader.FieldCount >= 3 && reader.GetFieldType(0) == typeof(int) && reader.GetFieldType(1) == typeof(int))
                    {
                        deptId = reader.GetInt32(0);
                        catId = reader.GetInt32(1);
                        catName = reader.GetString(2);
                    }
                    else
                    {
                        catId = reader.GetInt32(0);
                        catName = reader.GetString(1);
                        deptId = reader.FieldCount > 2 && !reader.IsDBNull(2) ? reader.GetInt32(2) : null;
                    }

                    results.Add(new MasterDataRecord(
                        Id: catId,
                        Name: catName,
                        ZoneId: null,
                        DepartmentId: deptId
                    ));
                }
                else if (normalizedMode is "getwards" or "wards" or "ward")
                {
                    // SP_Form_Data getWards returns: iWardId (0), sWardName (1), iZoneId (2)
                    int wardId = reader.GetInt32(0);
                    string wardName = NormalizeWardDisplay(reader.GetString(1));
                    int? zoneId = reader.FieldCount > 2 && !reader.IsDBNull(2) ? reader.GetInt32(2) : null;
                    results.Add(new MasterDataRecord(
                        Id: wardId,
                        Name: wardName,
                        ZoneId: zoneId
                    ));
                }
                else
                {
                    int? extraId = reader.FieldCount > 2 && !reader.IsDBNull(2) ? reader.GetInt32(2) : null;
                    results.Add(new MasterDataRecord(
                        Id: reader.GetInt32(0),
                        Name: reader.GetString(1),
                        ZoneId: extraId
                    ));
                }
            }

            if (results.Count > 0)
                return results;
        }
        catch
        {
            // Fallback to direct queries if SP_Form_Data fails or does not exist
        }

        // Direct SQL fallback if SP_Form_Data returns empty or throws error
        string fallbackQuery = normalizedMode switch
        {
            "getdepartments" or "departments" or "department" =>
                "SELECT iDepartmentId, sDepartmentName FROM [master].[Department] WHERE (bIsActive = 1 OR bIsActive IS NULL) ORDER BY sDepartmentName",
            "getcategories" or "categories" or "category" =>
                id.HasValue
                    ? $"SELECT iCategoryId, sCategoryName, iDepartmentId FROM [master].[Category] WHERE (bIsActive = 1 OR bIsActive IS NULL) AND iDepartmentId = {id.Value} ORDER BY sCategoryName"
                    : "SELECT iCategoryId, sCategoryName, iDepartmentId FROM [master].[Category] WHERE (bIsActive = 1 OR bIsActive IS NULL) ORDER BY sCategoryName",
            "getzones" or "zones" or "zone" =>
                "SELECT iZoneId, sZoneName FROM [master].[Zone] WHERE (bIsActive = 1 OR bIsActive IS NULL) ORDER BY sZoneName",
            "getwards" or "wards" or "ward" =>
                id.HasValue
                    ? $"SELECT iWardId, sWardName, iZoneId FROM [master].[Ward] WHERE (bIsActive = 1 OR bIsActive IS NULL) AND iZoneId = {id.Value} ORDER BY iWardNumber"
                    : "SELECT iWardId, sWardName, iZoneId FROM [master].[Ward] WHERE (bIsActive = 1 OR bIsActive IS NULL) ORDER BY iWardNumber",
            "getroles" or "roles" or "role" =>
                "SELECT iRoleId, sRoleName FROM [master].[Role] WHERE (bIsActive = 1 OR bIsActive IS NULL) ORDER BY iRoleId",
            "status" =>
                "SELECT iStatusId, sStatus FROM [master].[Status] WHERE (bIsActive = 1 OR bIsActive IS NULL) ORDER BY iStatusId",
            "filetype" or "filetypes" =>
                "SELECT iFileTypeId, sFileType FROM [master].[FileType] WHERE (bIsActive = 1 OR bIsActive IS NULL) ORDER BY iFileTypeId",
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(fallbackQuery))
            return results;

        await using var fallbackCmd = new SqlCommand(fallbackQuery, (SqlConnection)connection);
        await using var fallbackReader = await fallbackCmd.ExecuteReaderAsync(ct);
        while (await fallbackReader.ReadAsync(ct))
        {
            if (normalizedMode is "category" or "getcategories")
            {
                int catId = fallbackReader.GetInt32(0);
                string catName = fallbackReader.GetString(1);
                int? deptId = fallbackReader.FieldCount > 2 && !fallbackReader.IsDBNull(2) ? fallbackReader.GetInt32(2) : null;
                results.Add(new MasterDataRecord(
                    Id: catId,
                    Name: catName,
                    ZoneId: null,
                    DepartmentId: deptId
                ));
            }
            else
            {
                int? zoneId = fallbackReader.FieldCount > 2 && !fallbackReader.IsDBNull(2) ? fallbackReader.GetInt32(2) : null;
                var rawName = fallbackReader.GetString(1);
                var displayName = normalizedMode is "getwards" or "wards" or "ward"
                    ? NormalizeWardDisplay(rawName)
                    : rawName;
                results.Add(new MasterDataRecord(
                    Id: fallbackReader.GetInt32(0),
                    Name: displayName,
                    ZoneId: zoneId
                ));
            }
        }

        return results;
    }

    public async Task<IReadOnlyList<MenuPermissionRecord>> GetMenusByRoleAsync(int roleId, int? userId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[master].[sp_GetMenusByRole]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iRoleId", SqlDbType.Int) { Value = roleId });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = (object?)userId ?? DBNull.Value });

        var results = new List<MenuPermissionRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var translateOrd = reader.GetOrdinal("translateKey");
        var parentOrd = reader.GetOrdinal("parentMenuId");

        while (await reader.ReadAsync(ct))
        {
            results.Add(new MenuPermissionRecord(
                MenuId: reader.GetInt32(reader.GetOrdinal("menuId")),
                MenuKey: reader.GetString(reader.GetOrdinal("menuKey")),
                Label: reader.GetString(reader.GetOrdinal("label")),
                TranslateKey: reader.IsDBNull(translateOrd) ? null : reader.GetString(translateOrd),
                Icon: reader.GetString(reader.GetOrdinal("icon")),
                Route: reader.GetString(reader.GetOrdinal("route")),
                Placement: reader.GetString(reader.GetOrdinal("placement")),
                ParentMenuId: reader.IsDBNull(parentOrd) ? null : reader.GetInt32(parentOrd),
                DisplayOrder: reader.GetInt32(reader.GetOrdinal("displayOrder")),
                RequiresCreationRight: reader.GetBoolean(reader.GetOrdinal("requiresCreationRight")),
                CanView: reader.GetBoolean(reader.GetOrdinal("canView")),
                CanCreate: reader.GetBoolean(reader.GetOrdinal("canCreate")),
                CanEdit: reader.GetBoolean(reader.GetOrdinal("canEdit")),
                CanDelete: reader.GetBoolean(reader.GetOrdinal("canDelete")),
                CanApprove: reader.GetBoolean(reader.GetOrdinal("canApprove"))
            ));
        }

        return results;
    }

    public async Task<IReadOnlyList<RoleMenuMatrixItemRecord>> GetRoleMenuMatrixAsync(int? roleId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[master].[sp_Admin_GetRoleMenuMatrix]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iRoleId", SqlDbType.Int) { Value = (object?)roleId ?? DBNull.Value });

        var results = new List<RoleMenuMatrixItemRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new RoleMenuMatrixItemRecord(
                RoleId: reader.GetInt32(reader.GetOrdinal("roleId")),
                RoleName: reader.GetString(reader.GetOrdinal("roleName")),
                MenuId: reader.GetInt32(reader.GetOrdinal("menuId")),
                MenuKey: reader.GetString(reader.GetOrdinal("menuKey")),
                Label: reader.GetString(reader.GetOrdinal("label")),
                Icon: reader.GetString(reader.GetOrdinal("icon")),
                Route: reader.GetString(reader.GetOrdinal("route")),
                Placement: reader.GetString(reader.GetOrdinal("placement")),
                DisplayOrder: reader.GetInt32(reader.GetOrdinal("displayOrder")),
                MenuIsActive: reader.GetBoolean(reader.GetOrdinal("menuIsActive")),
                CanView: reader.GetBoolean(reader.GetOrdinal("canView")),
                CanCreate: reader.GetBoolean(reader.GetOrdinal("canCreate")),
                CanEdit: reader.GetBoolean(reader.GetOrdinal("canEdit")),
                CanDelete: reader.GetBoolean(reader.GetOrdinal("canDelete")),
                CanApprove: reader.GetBoolean(reader.GetOrdinal("canApprove"))
            ));
        }

        return results;
    }

    public async Task<int> SaveRoleMenuPermissionsAsync(
        int roleId, IReadOnlyList<RoleMenuPermissionUpdateItem> permissions, int updatedBy, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[master].[sp_Admin_SaveRoleMenuPermissions]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        var json = JsonSerializer.Serialize(permissions, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        cmd.Parameters.Add(new SqlParameter("@iRoleId", SqlDbType.Int) { Value = roleId });
        cmd.Parameters.Add(new SqlParameter("@sPermissionsJson", SqlDbType.NVarChar, -1) { Value = json });
        cmd.Parameters.Add(new SqlParameter("@iUpdatedBy", SqlDbType.Int) { Value = updatedBy });

        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null || result == DBNull.Value ? 0 : Convert.ToInt32(result);
    }

    private static string NormalizeWardDisplay(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        return Regex.Replace(
            value,
            @"\bward\b",
            match => char.IsUpper(match.Value[0]) ? "Block" : "block",
            RegexOptions.IgnoreCase);
    }
}
