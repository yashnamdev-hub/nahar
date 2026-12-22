using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

public sealed record CreateUserResult(
    int UserId,
    bool TemporaryPasswordGenerated,
    bool WhatsAppQueued,
    bool EmailQueued
);

/// <summary>
/// Application service for system administration: users, categories, wards, IP whitelist, retention policies.
/// </summary>
public interface IAdminService
{
    // ─── Users ──────────────────────────────────────────────────────────────────

    Task<Result<PagedResult<UserRecord>>> GetUsersAsync(
        PaginationParams pagination, int requestedBy, int? callerZoneId,
        bool isZonalAdmin, int? filterZoneId, int? filterDepartmentId, int? filterRoleId,
        bool? filterIsActive, string? searchText,
        CancellationToken ct = default);

    Task<Result<CreateUserResult>> CreateUserAsync(
        string username, string email, string? phone, string? whatsappNumber,
        string? password, int roleId, int? departmentId, int? zoneId,
        string fullName, string languagePreference, int createdBy,
        int? callerRoleId = null,
        CancellationToken ct = default);

    Task<Result> DeactivateUserAsync(int userId, int deactivatedBy, CancellationToken ct = default);

    // ─── Departments (Main Categories) ───────────────────────────────────────────

    Task<Result<IReadOnlyList<DepartmentWithCountRecord>>> GetDepartmentsAsync(
        bool includeInactive = false, CancellationToken ct = default);

    Task<Result<int>> CreateDepartmentAsync(
        string name, string? code, int? zoneId, int createdBy,
        CancellationToken ct = default);

    Task<Result> UpdateDepartmentAsync(
        int departmentId, string name, string? code, int? zoneId, bool isActive, int updatedBy,
        CancellationToken ct = default);

    Task<Result> DeleteDepartmentAsync(
        int departmentId, int updatedBy, CancellationToken ct = default);

    // ─── Categories (Sub-Categories) ────────────────────────────────────────────

    Task<Result<IReadOnlyList<CategoryWithCountRecord>>> GetCategoriesAsync(
        int? departmentId = null, CancellationToken ct = default);

    Task<Result<int>> CreateCategoryAsync(
        string name, string? namePa, string? description, string colorCode, int? departmentId, int createdBy,
        CancellationToken ct = default);

    Task<Result> UpdateCategoryAsync(
        int categoryId, string name, string? namePa, string? description, string? colorCode, bool isActive, int? departmentId,
        CancellationToken ct = default);

    Task<Result> DeleteCategoryAsync(int categoryId, CancellationToken ct = default);

    // ─── Sub-Categories ─────────────────────────────────────────────────────────

    Task<Result<IReadOnlyList<SubCategoryWithCountRecord>>> GetSubCategoriesAsync(
        int? categoryId = null, int? departmentId = null, CancellationToken ct = default);

    Task<Result<int>> CreateSubCategoryAsync(
        string name, string? description, int? categoryId, int createdBy,
        CancellationToken ct = default);

    Task<Result> UpdateSubCategoryAsync(
        int subCategoryId, string name, string? description, bool isActive, int? categoryId,
        CancellationToken ct = default);

    Task<Result> DeleteSubCategoryAsync(int subCategoryId, CancellationToken ct = default);

    // ─── Zones ──────────────────────────────────────────────────────────────────

    Task<Result<IReadOnlyList<ZoneWithCountRecord>>> GetZonesAsync(
        bool includeInactive = false, CancellationToken ct = default);

    Task<Result<int>> CreateZoneAsync(
        string name, string? code, int createdBy, CancellationToken ct = default);

    Task<Result> UpdateZoneAsync(
        int zoneId, string name, string? code, bool isActive, int updatedBy, CancellationToken ct = default);

    Task<Result> DeleteZoneAsync(
        int zoneId, int updatedBy, CancellationToken ct = default);

    // ─── Wards (Blocks) ─────────────────────────────────────────────────────────

    Task<Result<IReadOnlyList<WardWithCountRecord>>> GetAllWardsWithCountsAsync(
        int? zoneId = null, bool includeInactive = false, CancellationToken ct = default);

    Task<Result<PagedResult<WardRecord>>> GetWardsAsync(
        PaginationParams pagination, int? zoneId, bool? isActive,
        CancellationToken ct = default);

    Task<Result<int>> CreateWardAsync(string wardNumber, string wardName, int zoneId, int createdBy, CancellationToken ct = default);

    Task<Result> UpdateWardAsync(int wardId, string wardNumber, string wardName, CancellationToken ct = default, int? zoneId = null, bool? isActive = null, int updatedBy = 0);

    Task<Result> ActivateWardAsync(int wardId, CancellationToken ct = default);

    Task<Result> DeactivateWardAsync(int wardId, CancellationToken ct = default);

    // ─── IP Whitelist ────────────────────────────────────────────────────────────

    Task<Result<IReadOnlyList<IpWhitelistRecord>>> GetIpWhitelistAsync(CancellationToken ct = default);

    Task<Result<int>> AddIpWhitelistAsync(
        string ipAddress, string? description, int addedBy,
        CancellationToken ct = default);

    Task<Result> RemoveIpWhitelistAsync(int entryId, CancellationToken ct = default);

    // ─── Retention Policies ──────────────────────────────────────────────────────

    Task<Result<IReadOnlyList<RetentionPolicyRecord>>> GetRetentionPoliciesAsync(CancellationToken ct = default);

    Task<Result<int>> ConfigureRetentionPolicyAsync(
        int categoryId, int retentionDays, string? action,
        int configuredBy, CancellationToken ct = default);
}
