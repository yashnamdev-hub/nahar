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

        await using var cmd = new SqlCommand("[master].[SP_Form_Data]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@sMode", SqlDbType.VarChar, 50) { Value = mode.Trim() });
        cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (normalizedMode is "category" or "getcategories" or "categories")
            {
                int catId;
                string catName;
                int? deptId = null;

                if (reader.FieldCount >= 3 && reader.GetName(0).Equals("iDepartmentId", StringComparison.OrdinalIgnoreCase))
                {
                    deptId = reader.IsDBNull(0) ? null : reader.GetInt32(0);
                    catId = reader.GetInt32(1);
                    catName = reader.GetString(2);
                }
                else if (reader.FieldCount >= 3 && reader.GetName(2).Equals("iDepartmentId", StringComparison.OrdinalIgnoreCase))
                {
                    catId = reader.GetInt32(0);
                    catName = reader.GetString(1);
                    deptId = reader.IsDBNull(2) ? null : reader.GetInt32(2);
                }
                else if (reader.FieldCount >= 3 && reader.GetFieldType(0) == typeof(int) && reader.GetFieldType(1) == typeof(int))
                {
                    deptId = reader.IsDBNull(0) ? null : reader.GetInt32(0);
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
