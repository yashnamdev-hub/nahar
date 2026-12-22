using System.ComponentModel.DataAnnotations;
using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Constants;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Administrative endpoints for user management, categories, wards,
/// IP whitelist, and retention policy configuration.
/// Requires authentication. Zone-scoped for Zonal_Admin, full access for Super_Admin.
/// </summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize]
public class AdminController : ControllerBase
{
    private readonly IAdminService _adminService;
    private readonly ILogger<AdminController> _logger;

    public AdminController(IAdminService adminService, ILogger<AdminController> logger)
    {
        _adminService = adminService;
        _logger = logger;
    }

    // ═══════════════════════════════════════════════════════════════════════════════
    // USER MANAGEMENT (Zonal_Admin+ : zone-scoped, Super_Admin: all zones)
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Get a paged list of users. Zone-scoped for Zonal_Admin.
    /// </summary>
    [HttpGet("users")]
    [ProducesResponseType(typeof(PagedResult<UserRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? zoneId = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? roleId = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var (userId, callerZoneId, _) = ExtractUserClaims();
        var isZonalAdmin = callerZoneId.HasValue;

        var result = await _adminService.GetUsersAsync(
            new PaginationParams(page, pageSize), userId, callerZoneId, isZonalAdmin,
            zoneId, departmentId, roleId, isActive, search, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Create a new user. Zone-scoped for Zonal_Admin (can only create in their zone).
    /// </summary>
    [HttpPost("users")]
    [ProducesResponseType(typeof(CreateUserResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CreateUser(
        [FromBody] CreateUserRequestDto request,
        CancellationToken ct)
    {
        var (userId, callerZoneId, _) = ExtractUserClaims();
        var callerRoleId = ExtractUserRoleId();

        // Zonal_Admin can only create users within their zone
        if (callerZoneId.HasValue && request.ZoneId.HasValue && request.ZoneId.Value != callerZoneId.Value)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "Zonal administrators can only create users within their own zone.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        _logger.LogInformation(
            "User creation initiated by admin {AdminId} for {Username}",
            userId, request.Username);

        var result = await _adminService.CreateUserAsync(
            request.Username, request.Email, request.Phone, request.WhatsappNumber,
            request.Password, request.RoleId, request.DepartmentId, request.ZoneId,
            request.FullName, request.LanguagePreference ?? "en", userId, callerRoleId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/user-creation-failed",
                title: "User Creation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(
            $"/api/v1/admin/users/{result.Value.UserId}",
            new CreateUserResponseDto(
                Success: true,
                UserId: result.Value.UserId,
                TemporaryPasswordGenerated: result.Value.TemporaryPasswordGenerated,
                WhatsAppQueued: result.Value.WhatsAppQueued,
                EmailQueued: result.Value.EmailQueued
            ));
    }

    /// <summary>
    /// Deactivate a user account — revokes all sessions and prevents login.
    /// </summary>
    [HttpDelete("users/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DeactivateUser(int id, CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();

        _logger.LogWarning(
            "User deactivation requested by admin {AdminId} for user {TargetUserId}",
            userId, id);

        var result = await _adminService.DeactivateUserAsync(id, userId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/user-deactivation-failed",
                title: "User Deactivation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════════════
    // CATEGORY MANAGEMENT (Zonal_Admin+)
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Get all categories with document counts.
    /// </summary>
    // ═══════════════════════════════════════════════════════════════════════════════
    // DEPARTMENT (MAIN CATEGORY) MANAGEMENT
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// List all active departments (main categories) with sub-category and document counts.
    /// </summary>
    [HttpGet("departments")]
    [ProducesResponseType(typeof(IReadOnlyList<DepartmentWithCountRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDepartments(
        [FromQuery] bool includeInactive = false,
        CancellationToken ct = default)
    {
        var result = await _adminService.GetDepartmentsAsync(includeInactive, ct);
        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/departments-fetch-failed",
                title: "Failed to Load Departments",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Create a new department (main category).
    /// </summary>
    [HttpPost("departments")]
    [ProducesResponseType(typeof(CreateDepartmentResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDepartment(
        [FromBody] CreateDepartmentRequestDto request,
        CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();
        var result = await _adminService.CreateDepartmentAsync(
            request.Name, request.Code, request.ZoneId, userId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/department-creation-failed",
                title: "Department Creation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(
            $"/api/v1/admin/departments/{result.Value}",
            new CreateDepartmentResponseDto(result.Value));
    }

    /// <summary>
    /// Update an existing department (main category).
    /// </summary>
    [HttpPut("departments/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateDepartment(
        int id,
        [FromBody] UpdateDepartmentRequestDto request,
        CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();
        var result = await _adminService.UpdateDepartmentAsync(
            id, request.Name, request.Code, request.ZoneId, request.IsActive, userId, ct);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Department Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/department-update-failed",
                title: "Department Update Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Remove or deactivate a department (main category) and handle child categories safely.
    /// </summary>
    [HttpDelete("departments/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDepartment(int id, CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();
        var result = await _adminService.DeleteDepartmentAsync(id, userId, ct);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Department Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/department-deletion-failed",
                title: "Department Deletion Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    [HttpGet("categories")]
    [ProducesResponseType(typeof(IReadOnlyList<CategoryWithCountRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCategories(
        [FromQuery] int? departmentId = null,
        CancellationToken ct = default)
    {
        var result = await _adminService.GetCategoriesAsync(departmentId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Create a new document category.
    /// </summary>
    [HttpPost("categories")]
    [ProducesResponseType(typeof(CreateCategoryResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateCategory(
        [FromBody] CreateCategoryRequestDto request,
        CancellationToken ct)
    {
        var result = await _adminService.CreateCategoryAsync(
            request.Name, request.NamePa, request.Description,
            request.ColorCode ?? "#3B82F6", request.DepartmentId, ExtractUserClaims().UserId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/category-creation-failed",
                title: "Category Creation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(
            $"/api/v1/admin/categories/{result.Value}",
            new CreateCategoryResponseDto(result.Value));
    }

    /// <summary>
    /// Update an existing document category.
    /// </summary>
    [HttpPut("categories/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateCategory(
        int id,
        [FromBody] UpdateCategoryRequestDto request,
        CancellationToken ct)
    {
        var result = await _adminService.UpdateCategoryAsync(
            id, request.Name, request.NamePa, request.Description, request.ColorCode, request.IsActive, request.DepartmentId, ct);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Category Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/category-update-failed",
                title: "Category Update Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Deactivate (soft-delete) a document category.
    /// </summary>
    [HttpDelete("categories/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> DeleteCategory(int id, CancellationToken ct)
    {
        var result = await _adminService.DeleteCategoryAsync(id, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/category-deletion-failed",
                title: "Category Deletion Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════════════
    // WARD MANAGEMENT (Zonal_Admin+ : zone-scoped)
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// List all active sub-categories with document counts, optionally filtered by categoryId or departmentId.
    /// </summary>
    [HttpGet("subcategories")]
    [ProducesResponseType(typeof(IReadOnlyList<SubCategoryWithCountRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSubCategories(
        [FromQuery] int? categoryId = null,
        [FromQuery] int? departmentId = null,
        CancellationToken ct = default)
    {
        var result = await _adminService.GetSubCategoriesAsync(categoryId, departmentId, ct);
        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Create a new sub-category inside a category.
    /// </summary>
    [HttpPost("subcategories")]
    [ProducesResponseType(typeof(CreateSubCategoryResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateSubCategory(
        [FromBody] CreateSubCategoryRequestDto request,
        CancellationToken ct)
    {
        var result = await _adminService.CreateSubCategoryAsync(
            request.Name, request.Description, request.CategoryId, ExtractUserClaims().UserId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/subcategory-creation-failed",
                title: "Sub-Category Creation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(
            $"/api/v1/admin/subcategories/{result.Value}",
            new CreateSubCategoryResponseDto(result.Value));
    }

    /// <summary>
    /// Update an existing sub-category.
    /// </summary>
    [HttpPut("subcategories/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateSubCategory(
        int id,
        [FromBody] UpdateSubCategoryRequestDto request,
        CancellationToken ct)
    {
        var result = await _adminService.UpdateSubCategoryAsync(
            id, request.Name, request.Description, request.IsActive, request.CategoryId, ct);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Sub-Category Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/subcategory-update-failed",
                title: "Sub-Category Update Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Remove or deactivate a sub-category.
    /// </summary>
    [HttpDelete("subcategories/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteSubCategory(int id, CancellationToken ct)
    {
        var result = await _adminService.DeleteSubCategoryAsync(id, ct);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Sub-Category Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/subcategory-deletion-failed",
                title: "Sub-Category Deletion Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════════════
    // ZONE MANAGEMENT
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// List all active zones with block and document counts.
    /// </summary>
    [HttpGet("zones")]
    [ProducesResponseType(typeof(IReadOnlyList<ZoneWithCountRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetZones(
        [FromQuery] bool includeInactive = false,
        CancellationToken ct = default)
    {
        var result = await _adminService.GetZonesAsync(includeInactive, ct);
        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/zones-fetch-failed",
                title: "Failed to Load Zones",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Create a new zone.
    /// </summary>
    [HttpPost("zones")]
    [ProducesResponseType(typeof(CreateZoneResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateZone(
        [FromBody] CreateZoneRequestDto request,
        CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();
        var result = await _adminService.CreateZoneAsync(request.Name, request.Code, userId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/zone-creation-failed",
                title: "Zone Creation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(
            $"/api/v1/admin/zones/{result.Value}",
            new CreateZoneResponseDto(result.Value));
    }

    /// <summary>
    /// Update an existing zone.
    /// </summary>
    [HttpPut("zones/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateZone(
        int id,
        [FromBody] UpdateZoneRequestDto request,
        CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();
        var result = await _adminService.UpdateZoneAsync(id, request.Name, request.Code, request.IsActive, userId, ct);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Zone Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/zone-update-failed",
                title: "Zone Update Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Remove or deactivate a zone.
    /// </summary>
    [HttpDelete("zones/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteZone(int id, CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();
        var result = await _adminService.DeleteZoneAsync(id, userId, ct);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Zone Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/zone-deletion-failed",
                title: "Zone Deletion Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// List all blocks (wards) with zone name and document counts.
    /// </summary>
    [HttpGet("wards/list")]
    [ProducesResponseType(typeof(IReadOnlyList<WardWithCountRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWardsList(
        [FromQuery] int? zoneId = null,
        [FromQuery] bool includeInactive = false,
        CancellationToken ct = default)
    {
        var (_, callerZoneId, _) = ExtractUserClaims();
        var effectiveZoneId = callerZoneId ?? zoneId;

        var result = await _adminService.GetAllWardsWithCountsAsync(effectiveZoneId, includeInactive, ct);
        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Get a paged list of wards. Zone-scoped for Zonal_Admin.
    /// </summary>
    [HttpGet("wards")]
    [ProducesResponseType(typeof(PagedResult<WardRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWards(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? zoneId = null,
        [FromQuery] bool? isActive = null,
        CancellationToken ct = default)
    {
        var (_, callerZoneId, _) = ExtractUserClaims();

        // Zonal_Admin can only see wards in their zone
        var effectiveZoneId = callerZoneId ?? zoneId;

        var result = await _adminService.GetWardsAsync(
            new PaginationParams(page, pageSize), effectiveZoneId, isActive, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Create a new ward within a zone. Zonal_Admin can only create in their own zone.
    /// </summary>
    [HttpPost("wards")]
    [ProducesResponseType(typeof(CreateWardResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CreateWard(
        [FromBody] CreateWardRequestDto request,
        CancellationToken ct)
    {
        var (userId, callerZoneId, _) = ExtractUserClaims();

        // Zonal_Admin can only create wards in their zone when a zone is explicitly provided
        if (request.ZoneId > 0 && callerZoneId.HasValue && request.ZoneId != callerZoneId.Value)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "Zonal administrators can only create blocks within their own zone.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        _logger.LogInformation(
            "Ward creation initiated by admin {AdminId} for zone {ZoneId}",
            userId, request.ZoneId);

        var result = await _adminService.CreateWardAsync(
            request.WardNumber.ToString(), request.Name, request.ZoneId, userId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/block-creation-failed",
                title: "Block Creation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(
            $"/api/v1/admin/wards/{result.Value}",
            new CreateWardResponseDto(result.Value));
    }

    /// <summary>
    /// Update an existing ward's details.
    /// </summary>
    [HttpPut("wards/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateWard(
        int id,
        [FromBody] UpdateWardRequestDto request,
        CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();
        var result = await _adminService.UpdateWardAsync(
            id, request.WardNumber.ToString(), request.Name ?? string.Empty, ct,
            request.ZoneId, request.IsActive, userId);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Block Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/block-update-failed",
                title: "Block Update Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Reactivate a deactivated ward (block).
    /// </summary>
    [HttpPut("wards/{id:int}/activate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ActivateWard(int id, CancellationToken ct)
    {
        var result = await _adminService.ActivateWardAsync(id, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/block-activation-failed",
                title: "Block Activation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Deactivate a ward (prevents new documents from being assigned).
    /// </summary>
    [HttpDelete("wards/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> DeactivateWard(int id, CancellationToken ct)
    {
        var result = await _adminService.DeactivateWardAsync(id, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/block-deactivation-failed",
                title: "Block Deactivation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════════════
    // IP WHITELIST MANAGEMENT (Super_Admin only)
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Get all active IP whitelist entries. Super_Admin only.
    /// </summary>
    [HttpGet("ip-whitelist")]
    [ProducesResponseType(typeof(IReadOnlyList<IpWhitelistRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetIpWhitelist(CancellationToken ct)
    {
        var (_, callerZoneId, _) = ExtractUserClaims();

        // Only Super_Admin (zone_id is null/empty) can manage IP whitelist
        if (callerZoneId.HasValue)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "IP whitelist management requires Super_Admin privileges.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        var result = await _adminService.GetIpWhitelistAsync(ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Add an IP address to the whitelist. Super_Admin only.
    /// </summary>
    [HttpPost("ip-whitelist")]
    [ProducesResponseType(typeof(AddIpWhitelistResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> AddIpWhitelist(
        [FromBody] AddIpWhitelistRequestDto request,
        CancellationToken ct)
    {
        var (userId, callerZoneId, _) = ExtractUserClaims();

        // Only Super_Admin can manage IP whitelist
        if (callerZoneId.HasValue)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "IP whitelist management requires Super_Admin privileges.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        _logger.LogInformation(
            "IP whitelist addition by admin {AdminId}: {IpAddress}",
            userId, request.IpAddress);

        var result = await _adminService.AddIpWhitelistAsync(
            request.IpAddress, request.Description, userId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/ip-whitelist-add-failed",
                title: "IP Whitelist Addition Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(
            $"/api/v1/admin/ip-whitelist/{result.Value}",
            new AddIpWhitelistResponseDto(result.Value));
    }

    /// <summary>
    /// Remove (deactivate) an IP address from the whitelist. Super_Admin only.
    /// </summary>
    [HttpDelete("ip-whitelist/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RemoveIpWhitelist(int id, CancellationToken ct)
    {
        var (userId, callerZoneId, _) = ExtractUserClaims();

        // Only Super_Admin can manage IP whitelist
        if (callerZoneId.HasValue)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "IP whitelist management requires Super_Admin privileges.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        _logger.LogWarning(
            "IP whitelist removal by admin {AdminId}: entry {EntryId}",
            userId, id);

        var result = await _adminService.RemoveIpWhitelistAsync(id, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/ip-whitelist-remove-failed",
                title: "IP Whitelist Removal Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════════════
    // RETENTION POLICY MANAGEMENT (Super_Admin only)
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Get all active retention policies.
    /// </summary>
    [HttpGet("retention-policies")]
    [ProducesResponseType(typeof(IReadOnlyList<RetentionPolicyRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRetentionPolicies(CancellationToken ct)
    {
        var result = await _adminService.GetRetentionPoliciesAsync(ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Create or update a retention policy for a category. Super_Admin only.
    /// </summary>
    [HttpPost("retention-policies")]
    [ProducesResponseType(typeof(ConfigureRetentionPolicyResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ConfigureRetentionPolicy(
        [FromBody] ConfigureRetentionPolicyRequestDto request,
        CancellationToken ct)
    {
        var (userId, callerZoneId, _) = ExtractUserClaims();

        // Only Super_Admin can configure retention policies
        if (callerZoneId.HasValue)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "Retention policy configuration requires Super_Admin privileges.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        var result = await _adminService.ConfigureRetentionPolicyAsync(
            request.CategoryId, request.RetentionDays, request.Action, userId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/retention-policy-failed",
                title: "Retention Policy Configuration Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(
            $"/api/v1/admin/retention-policies/{result.Value}",
            new ConfigureRetentionPolicyResponseDto(result.Value));
    }

    /// <summary>
    /// Update an existing retention policy. Super_Admin only.
    /// </summary>
    [HttpPut("retention-policies/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> UpdateRetentionPolicy(
        int id,
        [FromBody] UpdateRetentionPolicyRequestDto request,
        CancellationToken ct)
    {
        var (userId, callerZoneId, _) = ExtractUserClaims();

        // Only Super_Admin can configure retention policies
        if (callerZoneId.HasValue)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "Retention policy configuration requires Super_Admin privileges.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        var result = await _adminService.ConfigureRetentionPolicyAsync(
            request.CategoryId, request.RetentionDays, request.Action, userId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/retention-policy-update-failed",
                title: "Retention Policy Update Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════════════
    // ROLE & MENU PERMISSIONS MANAGEMENT (Super_Admin only)
    // ═══════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Get the database-driven Role x Menu permissions matrix. Super_Admin only.
    /// </summary>
    [HttpGet("role-menus")]
    [ProducesResponseType(typeof(IReadOnlyList<RoleMenuMatrixItemRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetRoleMenuMatrix(
        [FromQuery] int? roleId = null,
        [FromServices] IMasterRepository masterRepository = null!,
        CancellationToken ct = default)
    {
        if (!IsStrictSuperAdmin())
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "Only Super Administrators can manage role and menu permissions.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        var matrix = await masterRepository.GetRoleMenuMatrixAsync(roleId, ct);
        return Ok(matrix);
    }

    /// <summary>
    /// Update menu visibility and permissions for a specific role directly in the database. Super_Admin only.
    /// </summary>
    [HttpPost("role-menus")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> SaveRoleMenuPermissions(
        [FromBody] SaveRoleMenuPermissionsRequestDto request,
        [FromServices] IMasterRepository masterRepository = null!,
        CancellationToken ct = default)
    {
        if (!IsStrictSuperAdmin())
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Access Denied",
                detail: "Only Super Administrators can manage role and menu permissions.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        if (request.RoleId <= 0 || request.Permissions is null || request.Permissions.Count == 0)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "RoleId and permissions list are required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var (userId, _, _) = ExtractUserClaims();
        var items = request.Permissions.Select(p => new RoleMenuPermissionUpdateItem(
            MenuId: p.MenuId,
            CanView: p.CanView,
            CanCreate: p.CanCreate,
            CanEdit: p.CanEdit,
            CanDelete: p.CanDelete,
            CanApprove: p.CanApprove,
            DisplayOrder: p.DisplayOrder,
            Label: p.Label,
            Placement: p.Placement
        )).ToList();

        var savedCount = await masterRepository.SaveRoleMenuPermissionsAsync(request.RoleId, items, userId, ct);
        return Ok(new { success = true, savedCount, message = "Role menu permissions saved successfully." });
    }

    // ═══════════════════════════════════════════════════════════════════════════════
    // HELPER METHODS
    // ═══════════════════════════════════════════════════════════════════════════════

    private bool IsStrictSuperAdmin()
    {
        var roleClaim = User.FindFirst("role")?.Value
            ?? User.FindFirst("role_id")?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        var normalized = (roleClaim ?? string.Empty).Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "");
        return normalized == "superadmin" || normalized == "1" ||
               User.IsInRole("Super_Admin") || User.IsInRole("SuperAdmin");
    }

    /// <summary>
    /// Checks if the authenticated user has Super_Admin privileges.
    /// </summary>
    private bool IsSuperAdmin()
    {
        var roleClaim = User.FindFirst("role")?.Value
            ?? User.FindFirst("role_id")?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        if (!string.IsNullOrWhiteSpace(roleClaim))
        {
            var normalized = roleClaim.Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "");
            if (normalized == "superadmin" || normalized == "5" || normalized == "1")
            {
                return true;
            }
        }

        return User.IsInRole("Super_Admin") || User.IsInRole("SuperAdmin");
    }

    /// <summary>
    /// Extracts the authenticated user's claims from the JWT token.
    /// Returns (UserId, ZoneId?, DepartmentId?). ZoneId/DepartmentId are null for Super_Admin.
    /// </summary>
    private (int UserId, int? ZoneId, int? DepartmentId) ExtractUserClaims()
    {
        var userIdClaim = User.FindFirst("sub")?.Value;
        if (!int.TryParse(userIdClaim, out var userId))
        {
            throw new UnauthorizedAccessException("User identity could not be resolved from token.");
        }

        // Super_Admin has unrestricted system-wide access across all zones/departments
        if (IsSuperAdmin())
        {
            return (userId, null, null);
        }

        int? zoneId = null;
        var zoneIdClaim = User.FindFirst("zone_id")?.Value;
        if (int.TryParse(zoneIdClaim, out var parsedZoneId) && parsedZoneId != 0)
        {
            zoneId = parsedZoneId;
        }

        int? departmentId = null;
        var deptIdClaim = User.FindFirst("department_id")?.Value;
        if (int.TryParse(deptIdClaim, out var parsedDeptId) && parsedDeptId != 0)
        {
            departmentId = parsedDeptId;
        }

        return (userId, zoneId, departmentId);
    }

    private int? ExtractUserRoleId()
    {
        var roleIdClaim = User.FindFirst("role")?.Value
            ?? User.FindFirst("role_id")?.Value
            ?? User.FindFirst("http://schemas.microsoft.com/ws/2008/06/identity/claims/role")?.Value;
        if (int.TryParse(roleIdClaim, out var parsedRoleId))
            return parsedRoleId;
        return null;
    }
}

// ═══════════════════════════════════════════════════════════════════════════════════
// REQUEST / RESPONSE DTOs
// ═══════════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Request DTO for creating a new user.
/// </summary>
public sealed record CreateUserRequestDto
{
    [Required(ErrorMessage = "Username is required.")]
    [MinLength(ValidationConstants.UsernameMinLength, ErrorMessage = "Username must be at least 3 characters.")]
    [MaxLength(ValidationConstants.UsernameMaxLength, ErrorMessage = "Username cannot exceed 30 characters.")]
    [RegularExpression(ValidationConstants.UsernameRegexPattern, ErrorMessage = "Username cannot contain spaces or invalid characters.")]
    public string Username { get; init; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [MaxLength(ValidationConstants.EmailMaxLength, ErrorMessage = "Email cannot exceed 30 characters.")]
    [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    [RegularExpression(ValidationConstants.EmailRegexPattern, ErrorMessage = "Email format is invalid.")]
    public string Email { get; init; } = string.Empty;

    [MaxLength(ValidationConstants.PhoneMaxLength, ErrorMessage = "Phone cannot exceed 10 digits.")]
    [RegularExpression(ValidationConstants.PhoneRegexPattern, ErrorMessage = "Phone must be a valid 10-digit number.")]
    public string? Phone { get; init; }

    [MaxLength(ValidationConstants.WhatsappMaxLength, ErrorMessage = "WhatsApp number cannot exceed 10 digits.")]
    [RegularExpression(ValidationConstants.PhoneRegexPattern, ErrorMessage = "WhatsApp number must be a valid 10-digit number.")]
    public string? WhatsappNumber { get; init; }

    [MaxLength(ValidationConstants.PasswordMaxLength, ErrorMessage = "Password cannot exceed 50 characters.")]
    public string? Password { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "A valid Role ID is required.")]
    public int RoleId { get; init; }

    public int? DepartmentId { get; init; }

    public int? ZoneId { get; init; }

    [Required(ErrorMessage = "Full name is required.")]
    [MinLength(ValidationConstants.FullNameMinLength, ErrorMessage = "Full name must be at least 2 characters.")]
    [MaxLength(ValidationConstants.FullNameMaxLength, ErrorMessage = "Full name cannot exceed 50 characters.")]
    public string FullName { get; init; } = string.Empty;

    [MaxLength(10)]
    public string? LanguagePreference { get; init; }
}

/// <summary>
/// Response DTO for successful user creation.
/// </summary>
public sealed record CreateUserResponseDto(
    bool Success,
    int UserId,
    bool TemporaryPasswordGenerated,
    bool WhatsAppQueued,
    bool EmailQueued
);

/// <summary>
/// Request DTO for creating a new category.
/// </summary>
public sealed record CreateCategoryRequestDto
{
    [Required(ErrorMessage = "Category name is required.")]
    [MaxLength(150, ErrorMessage = "Category name cannot exceed 150 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(ValidationConstants.StandardNameMaxLength)]
    public string? NamePa { get; init; }

    [MaxLength(ValidationConstants.DescriptionMaxLength)]
    public string? Description { get; init; }

    [MaxLength(20)]
    public string? ColorCode { get; init; }

    public int? DepartmentId { get; init; }
}

/// <summary>
/// Response DTO for successful category creation.
/// </summary>
public sealed record CreateCategoryResponseDto(int CategoryId);

/// <summary>
/// Request DTO for updating a category.
/// </summary>
public sealed record UpdateCategoryRequestDto
{
    [Required(ErrorMessage = "Category name is required.")]
    [MaxLength(150, ErrorMessage = "Category name cannot exceed 150 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(ValidationConstants.StandardNameMaxLength)]
    public string? NamePa { get; init; }

    [MaxLength(ValidationConstants.DescriptionMaxLength)]
    public string? Description { get; init; }

    public string ColorCode { get; init; } = "#3B82F6";
    public bool IsActive { get; init; } = true;
    public int? DepartmentId { get; init; }
}

public sealed record CreateSubCategoryRequestDto
{
    [Required(ErrorMessage = "Sub-category name is required.")]
    [MaxLength(150, ErrorMessage = "Sub-category name cannot exceed 150 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(ValidationConstants.DescriptionMaxLength)]
    public string? Description { get; init; }

    public int? CategoryId { get; init; }
}

public sealed record CreateSubCategoryResponseDto(int SubCategoryId);

public sealed record UpdateSubCategoryRequestDto
{
    [Required(ErrorMessage = "Sub-category name is required.")]
    [MaxLength(150, ErrorMessage = "Sub-category name cannot exceed 150 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(ValidationConstants.DescriptionMaxLength)]
    public string? Description { get; init; }

    public bool IsActive { get; init; } = true;
    public int? CategoryId { get; init; }
}

/// <summary>
/// Request DTO for creating a new department (main category).
/// </summary>
public sealed record CreateDepartmentRequestDto
{
    [Required(ErrorMessage = "Department name is required.")]
    [MaxLength(100, ErrorMessage = "Department name cannot exceed 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(10, ErrorMessage = "Department code cannot exceed 10 characters.")]
    public string? Code { get; init; }

    public int? ZoneId { get; init; }
}

/// <summary>
/// Response DTO for successful department creation.
/// </summary>
public sealed record CreateDepartmentResponseDto(int DepartmentId);

/// <summary>
/// Request DTO for updating a department (main category).
/// </summary>
public sealed record UpdateDepartmentRequestDto
{
    [Required(ErrorMessage = "Department name is required.")]
    [MaxLength(100, ErrorMessage = "Department name cannot exceed 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(10, ErrorMessage = "Department code cannot exceed 10 characters.")]
    public string? Code { get; init; }

    public int? ZoneId { get; init; }
    public bool IsActive { get; init; } = true;
}

/// <summary>
/// Request DTO for creating a new zone.
/// </summary>
public sealed record CreateZoneRequestDto
{
    [Required(ErrorMessage = "Zone name is required.")]
    [MaxLength(100, ErrorMessage = "Zone name cannot exceed 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(10, ErrorMessage = "Zone code cannot exceed 10 characters.")]
    public string? Code { get; init; }
}

/// <summary>
/// Response DTO for successful zone creation.
/// </summary>
public sealed record CreateZoneResponseDto(int ZoneId);

/// <summary>
/// Request DTO for updating a zone.
/// </summary>
public sealed record UpdateZoneRequestDto
{
    [Required(ErrorMessage = "Zone name is required.")]
    [MaxLength(100, ErrorMessage = "Zone name cannot exceed 100 characters.")]
    public string Name { get; init; } = string.Empty;

    [MaxLength(10, ErrorMessage = "Zone code cannot exceed 10 characters.")]
    public string? Code { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>
/// Request DTO for creating a new ward.
/// </summary>
public sealed record CreateWardRequestDto
{
    public int ZoneId { get; init; }
    public int WardNumber { get; init; }
    public string? Name { get; init; }
}

/// <summary>
/// Response DTO for successful ward creation.
/// </summary>
public sealed record CreateWardResponseDto(int WardId);

/// <summary>
/// Request DTO for updating a ward.
/// </summary>
public sealed record UpdateWardRequestDto
{
    public int WardNumber { get; init; }
    public string? Name { get; init; }
    public int? ZoneId { get; init; }
    public bool? IsActive { get; init; }
}

/// <summary>
/// Request DTO for adding an IP to the whitelist.
/// </summary>
public sealed record AddIpWhitelistRequestDto
{
    public string IpAddress { get; init; } = string.Empty;
    public string? Description { get; init; }
}

/// <summary>
/// Response DTO for successful IP whitelist addition.
/// </summary>
public sealed record AddIpWhitelistResponseDto(int Id);

/// <summary>
/// Request DTO for configuring a retention policy.
/// </summary>
public sealed record ConfigureRetentionPolicyRequestDto
{
    public int CategoryId { get; init; }
    public int RetentionDays { get; init; }
    public string Action { get; init; } = "archive";
    public bool IsActive { get; init; } = true;
}

/// <summary>
/// Response DTO for successful retention policy configuration.
/// </summary>
public sealed record ConfigureRetentionPolicyResponseDto(int PolicyId);

/// <summary>
/// Request DTO for updating a retention policy.
/// </summary>
public sealed record UpdateRetentionPolicyRequestDto
{
    public int CategoryId { get; init; }
    public int RetentionDays { get; init; }
    public string Action { get; init; } = "archive";
    public bool IsActive { get; init; } = true;
}

public sealed record SaveRoleMenuPermissionsRequestDto(
    int RoleId,
    List<RoleMenuPermissionUpdateDto> Permissions);

public sealed record RoleMenuPermissionUpdateDto(
    int MenuId,
    bool CanView,
    bool CanCreate,
    bool CanEdit,
    bool CanDelete,
    bool CanApprove,
    int? DisplayOrder = null,
    string? Label = null,
    string? Placement = null);
