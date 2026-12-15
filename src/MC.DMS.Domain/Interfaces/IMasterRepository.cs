namespace MC.DMS.Domain.Interfaces;

public record struct MasterDataRecord(int Id, string Name, int? ZoneId = null, int? DepartmentId = null);

public sealed record MenuPermissionRecord(
    int MenuId,
    string MenuKey,
    string Label,
    string? TranslateKey,
    string Icon,
    string Route,
    string Placement,
    int? ParentMenuId,
    int DisplayOrder,
    bool RequiresCreationRight,
    bool CanView,
    bool CanCreate,
    bool CanEdit,
    bool CanDelete,
    bool CanApprove);

public sealed record RoleMenuMatrixItemRecord(
    int RoleId,
    string RoleName,
    int MenuId,
    string MenuKey,
    string Label,
    string Icon,
    string Route,
    string Placement,
    int DisplayOrder,
    bool MenuIsActive,
    bool CanView,
    bool CanCreate,
    bool CanEdit,
    bool CanDelete,
    bool CanApprove);

public sealed record RoleMenuPermissionUpdateItem(
    int MenuId,
    bool CanView,
    bool CanCreate,
    bool CanEdit,
    bool CanDelete,
    bool CanApprove,
    int? DisplayOrder = null,
    string? Label = null,
    string? Placement = null);

public interface IMasterRepository
{
    Task<IReadOnlyList<MasterDataRecord>> GetMasterDataAsync(string mode, int? id = null, CancellationToken ct = default);

    Task<IReadOnlyList<MenuPermissionRecord>> GetMenusByRoleAsync(int roleId, int? userId = null, CancellationToken ct = default);

    Task<IReadOnlyList<RoleMenuMatrixItemRecord>> GetRoleMenuMatrixAsync(int? roleId = null, CancellationToken ct = default);

    Task<int> SaveRoleMenuPermissionsAsync(int roleId, IReadOnlyList<RoleMenuPermissionUpdateItem> permissions, int updatedBy, CancellationToken ct = default);
}
