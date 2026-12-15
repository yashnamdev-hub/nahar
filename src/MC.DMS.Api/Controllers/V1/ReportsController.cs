using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles reporting, analytics, and dashboard statistics endpoints.
/// All endpoints require authentication; data is scoped by the caller's role.
/// Requirements: 20.1, 20.2, 20.3, 20.4, 3.1
/// </summary>
[ApiController]
[Route("api/v1")]
[Authorize]
public class ReportsController : ControllerBase
{
    private readonly IReportService _reportService;
    private readonly IDocumentService _documentService;
    private readonly IDocumentAuditService _documentAuditService;
    private readonly ILogger<ReportsController> _logger;

    public ReportsController(
        IReportService reportService,
        IDocumentService documentService,
        IDocumentAuditService documentAuditService,
        ILogger<ReportsController> logger)
    {
        _reportService = reportService;
        _documentService = documentService;
        _documentAuditService = documentAuditService;
        _logger = logger;
    }

    /// <summary>
    /// Get user activity report — login frequency, documents accessed, actions per user over a date range.
    /// </summary>
    [HttpGet("reports/user-activity")]
    [ProducesResponseType(typeof(IReadOnlyList<UserActivityRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetUserActivityReport(
        [FromQuery] DateTime fromDate,
        [FromQuery] DateTime toDate,
        [FromQuery] int? zoneId = null,
        [FromQuery] int? departmentId = null,
        CancellationToken ct = default)
    {
        if (fromDate >= toDate)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "'fromDate' must be earlier than 'toDate'.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var (_, userZoneId, callerDeptId) = ExtractUserClaims();
        var effectiveZoneId = zoneId ?? (IsSuperAdmin() ? null : userZoneId);
        var effectiveDeptId = departmentId ?? (IsSuperAdmin() ? null : callerDeptId);

        var result = await _reportService.GetUserActivityReportAsync(
            fromDate, toDate, effectiveZoneId, effectiveDeptId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/report-failed",
                title: "Report Generation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Get category usage report — most accessed categories ranked by view count.
    /// </summary>
    [HttpGet("reports/categories")]
    [ProducesResponseType(typeof(IReadOnlyList<CategoryReportRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCategoryReport(
        [FromQuery] DateTime fromDate,
        [FromQuery] DateTime toDate,
        [FromQuery] int? zoneId = null,
        CancellationToken ct = default)
    {
        if (fromDate >= toDate)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "'fromDate' must be earlier than 'toDate'.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var (_, userZoneId, _) = ExtractUserClaims();
        var effectiveZoneId = zoneId ?? (IsSuperAdmin() ? null : userZoneId);

        var result = await _reportService.GetCategoryReportAsync(fromDate, toDate, effectiveZoneId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/report-failed",
                title: "Report Generation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Get department stats report — records scanned, indexed, and uploaded per department.
    /// </summary>
    [HttpGet("reports/departments")]
    [ProducesResponseType(typeof(IReadOnlyList<DepartmentReportRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetDepartmentReport(
        [FromQuery] DateTime fromDate,
        [FromQuery] DateTime toDate,
        [FromQuery] int? zoneId = null,
        CancellationToken ct = default)
    {
        if (fromDate >= toDate)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "'fromDate' must be earlier than 'toDate'.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var (_, userZoneId, _) = ExtractUserClaims();
        var effectiveZoneId = zoneId ?? (IsSuperAdmin() ? null : userZoneId);

        var result = await _reportService.GetDepartmentReportAsync(fromDate, toDate, effectiveZoneId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/report-failed",
                title: "Report Generation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Get Admin User Productivity & Work Report — mobile, role, work status, files, and pages digitized/approved/reviewed.
    /// </summary>
    [HttpGet("reports/admin/user-productivity")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminUserProductivityRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetAdminUserProductivityReport(
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int? userId = null,
        [FromQuery] int? roleId = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? zoneId = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] string? searchText = null,
        CancellationToken ct = default)
    {
        var (callerUserId, userZoneId, callerDeptId) = ExtractUserClaims();
        
        int? effectiveUserId = userId;
        int? effectiveDeptId = departmentId;
        int? effectiveZoneId = zoneId;

        if (IsAdminOrSupervisor() || IsSuperAdmin())
        {
            // Admins & Supervisors can view all users across all zones and departments by default
            effectiveUserId = userId;
            effectiveDeptId = departmentId;
            effectiveZoneId = zoneId;
        }
        else if (IsMaker() || IsChecker())
        {
            // Pure individual Makers & Checkers can strictly only see their own productivity metrics
            effectiveUserId = callerUserId;
            effectiveDeptId = null;
            effectiveZoneId = null;
        }
        else if (IsDepartmentAdmin())
        {
            // Department Admins are scoped to their department
            effectiveDeptId ??= callerDeptId;
            effectiveZoneId = zoneId;
        }
        else
        {
            effectiveZoneId = zoneId;
        }

        var result = await _reportService.GetAdminUserProductivityReportAsync(
            fromDate, toDate, effectiveUserId, roleId, effectiveDeptId, effectiveZoneId, isActive, searchText, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/report-failed",
                title: "Report Generation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Get Department-wise Progress Report — total files, total pages, approved, rejected, and completion rates.
    /// </summary>
    [HttpGet("reports/department-progress")]
    [ProducesResponseType(typeof(IReadOnlyList<DepartmentProgressRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetDepartmentProgressReport(
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int? zoneId = null,
        CancellationToken ct = default)
    {
        var (_, userZoneId, _) = ExtractUserClaims();
        var effectiveZoneId = zoneId ?? (IsSuperAdmin() ? null : userZoneId);

        var result = await _reportService.GetDepartmentProgressReportAsync(fromDate, toDate, effectiveZoneId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/report-failed",
                title: "Report Generation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Get Daily Intake vs Rejection Report — daily volume, approval, rejection, and rejection rate trends.
    /// </summary>
    [HttpGet("reports/daily-intake-rejection")]
    [ProducesResponseType(typeof(IReadOnlyList<DailyIntakeVsRejectionRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetDailyIntakeVsRejectionReport(
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? zoneId = null,
        CancellationToken ct = default)
    {
        var (_, userZoneId, callerDeptId) = ExtractUserClaims();
        var effectiveDeptId = departmentId ?? (IsSuperAdmin() ? null : callerDeptId);
        var effectiveZoneId = zoneId ?? (IsSuperAdmin() ? null : userZoneId);

        var result = await _reportService.GetDailyIntakeVsRejectionReportAsync(fromDate, toDate, effectiveDeptId, effectiveZoneId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/report-failed",
                title: "Report Generation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Export report data to PDF or Excel format.
    /// Returns the file as a downloadable attachment.
    /// </summary>
    [HttpGet("reports/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ExportReport(
        [FromQuery] string reportType,
        [FromQuery] string format,
        [FromQuery] DateTime fromDate,
        [FromQuery] DateTime toDate,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? zoneId = null,
        CancellationToken ct = default)
    {
        if (fromDate >= toDate)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "'fromDate' must be earlier than 'toDate'.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!TryParseReportType(reportType, out var parsedReportType))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: $"Invalid report type '{reportType}'. Accepted values: UserActivity, CategoryUsage, DepartmentStats, AdminUserProductivity, DepartmentProgress, DailyIntakeVsRejection.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!TryParseExportFormat(format, out var parsedFormat))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: $"Invalid export format '{format}'. Accepted values: Pdf, Excel, Xml.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var (userId, userZoneId, callerDeptId) = ExtractUserClaims();
        var effectiveZoneId = zoneId ?? (IsSuperAdmin() ? null : userZoneId);
        var effectiveDeptId = departmentId ?? (IsSuperAdmin() ? null : callerDeptId);

        var result = await _reportService.ExportReportAsync(
            parsedReportType, parsedFormat, fromDate, toDate,
            effectiveDeptId, effectiveZoneId, userId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/export-failed",
                title: "Export Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var export = result.Value;
        return File(export.FileContent, export.ContentType, export.FileName);
    }

    /// <summary>
    /// Get dashboard statistics (cached with 5-minute TTL in Redis).
    /// Returns aggregated counts scoped by the caller's role/zone/department.
    /// </summary>
    [HttpGet("dashboard/stats")]
    [ProducesResponseType(typeof(DashboardStatsRecord), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetDashboardStats(
        [FromQuery] int? userId = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        CancellationToken ct = default)
    {
        var (callerUserId, _, _) = ExtractUserClaims();

        // Admins, SuperAdmins, and Supervisors can view global stats (or filter by an explicit userId);
        // non-admin users only see their own stats.
        int? effectiveUserId = (IsAdminOrSupervisor() || IsSuperAdmin())
            ? userId
            : callerUserId;

        var result = await _documentService.GetDashboardStatsAsync(effectiveUserId, fromDate, toDate, ct);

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

    // ─── Helper Methods ───────────────────────────────────────────────────────────

    private (int UserId, int? ZoneId, int? DepartmentId) ExtractUserClaims()
    {
        var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value
            ?? User.FindFirst("UserId")?.Value;

        if (!int.TryParse(userIdClaim, out var userId))
        {
            throw new UnauthorizedAccessException("User identity could not be resolved from token.");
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

    private static bool TryParseReportType(string? value, out ReportType result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return Enum.TryParse(value, ignoreCase: true, out result);
    }

    private static bool TryParseExportFormat(string? value, out ExportFormat result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return Enum.TryParse(value, ignoreCase: true, out result);
    }

    private int ExtractUserRoleId()
    {
        var roleIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
            ?? User.FindFirst("role")?.Value
            ?? User.FindFirst("role_id")?.Value
            ?? User.FindFirst("http://schemas.microsoft.com/ws/2008/06/identity/claims/role")?.Value;

        if (int.TryParse(roleIdClaim, out var roleId))
            return roleId;

        return 0;
    }

    private string ExtractUserRole()
    {
        var roleClaim = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
            ?? User.FindFirst("role")?.Value
            ?? User.FindFirst("role_name")?.Value
            ?? User.FindFirst("http://schemas.microsoft.com/ws/2008/06/identity/claims/role")?.Value
            ?? string.Empty;

        return roleClaim.Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "");
    }

    private bool IsAdminOrSupervisor()
    {
        var roleId = ExtractUserRoleId();
        if (roleId == 1 || roleId == 2 || roleId == 3 || roleId == 6 || roleId == 9)
            return true;

        var roleStr = ExtractUserRole();
        if (roleStr == "1" || roleStr == "2" || roleStr == "3" || roleStr == "6" || roleStr == "9" ||
            roleStr.Contains("superadmin") || roleStr.Contains("admin") || roleStr.Contains("supervis") || roleStr.Contains("hod"))
        {
            return true;
        }

        return User.IsInRole("Super_Admin") || User.IsInRole("SuperAdmin") || User.IsInRole("Admin") ||
               User.IsInRole("Department_Admin") || User.IsInRole("Agency_Admin") || User.IsInRole("Supervisor");
    }

    private bool IsMaker()
    {
        if (IsAdminOrSupervisor()) return false;
        var roleId = ExtractUserRoleId();
        var roleStr = ExtractUserRole();
        return roleId == 7 || roleId == 4 || roleStr.Contains("maker") || roleStr == "operator" || roleStr == "staff" || roleStr == "4" || roleStr == "7";
    }

    private bool IsChecker()
    {
        if (IsAdminOrSupervisor()) return false;
        var roleId = ExtractUserRoleId();
        var roleStr = ExtractUserRole();
        return roleId == 8 || roleId == 5 || roleStr.Contains("checker") || roleStr == "5" || roleStr == "8";
    }

    private bool IsDepartmentAdmin()
    {
        var roleId = ExtractUserRoleId();
        var roleStr = ExtractUserRole();
        return roleId == 2 || roleId == 3 || roleStr.Contains("departmentadmin") || roleStr.Contains("hod") || roleStr.Contains("departmenthead") || roleStr == "2" || roleStr == "3";
    }

    private bool IsSuperAdmin()
    {
        var roleId = ExtractUserRoleId();
        if (roleId == 1) return true;

        var roleStr = ExtractUserRole();
        if (roleStr == "superadmin" || roleStr == "1" || roleStr == "admin")
        {
            return true;
        }

        return User.IsInRole("Super_Admin") || User.IsInRole("SuperAdmin") || User.IsInRole("Admin");
    }

    /// <summary>
    /// Global compliance audit trail report with filtering by date, user, action, zone, department, and search term.
    /// </summary>
    [HttpGet("reports/document-audit")]
    [ProducesResponseType(typeof(PagedResult<DocumentAuditRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetDocumentAuditReport(
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int? userId = null,
        [FromQuery] string? actionType = null,
        [FromQuery] string? zoneName = null,
        [FromQuery] string? departmentName = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await _documentAuditService.GetComplianceAuditLogAsync(
            fromDate, toDate, userId, actionType, zoneName, departmentName, search, page, pageSize, ct);
        return Ok(result);
    }

    /// <summary>
    /// Export compliance audit trail report to Excel (.xlsx).
    /// </summary>
    [HttpGet("reports/document-audit/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportDocumentAuditReport(
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int? userId = null,
        [FromQuery] string? actionType = null,
        [FromQuery] string? zoneName = null,
        [FromQuery] string? departmentName = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var bytes = await _documentAuditService.ExportComplianceAuditLogToExcelAsync(
            fromDate, toDate, userId, actionType, zoneName, departmentName, search, ct);

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"MCL_Document_Audit_Compliance_Report_{DateTime.UtcNow:yyyyMMdd_HHmm}.xlsx");
    }

    /// <summary>
    /// Get Scanned By & Scan Date aggregated statistics (person-wise file counts & date-wise breakdown).
    /// </summary>
    [HttpGet("reports/scanned-by-stats")]
    [ProducesResponseType(typeof(ScannedByStatsReportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetScannedByStatsReport(
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] string? search = null,
        [FromQuery] DateTime? scanDate = null,
        CancellationToken ct = default)
    {
        var result = await _reportService.GetScannedByStatsAsync(
            fromDate, toDate, search, scanDate, createdBy: null, ct: ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/report-failed",
                title: "Report Generation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Export Scanned By & Scan Date aggregated statistics to Excel (.xlsx) with strict DD-MM-YYYY dates.
    /// </summary>
    [HttpGet("reports/scanned-by-stats/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportScannedByStatsReport(
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] string? search = null,
        [FromQuery] DateTime? scanDate = null,
        [FromQuery] string? viewMode = null,
        CancellationToken ct = default)
    {
        var bytes = await _reportService.ExportScannedByStatsToExcelAsync(
            fromDate, toDate, search, scanDate, createdBy: null, viewMode: viewMode, ct: ct);

        var filePrefix = string.Equals(viewMode, "by-date", StringComparison.OrdinalIgnoreCase)
            ? "Scanned_By_Date_Wise_Report"
            : string.Equals(viewMode, "by-person", StringComparison.OrdinalIgnoreCase)
                ? "Scanned_By_Person_Report"
                : "Scanned_By_Stats_Report";

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"{filePrefix}_{DateTime.UtcNow:dd-MM-yyyy}.xlsx");
    }

    /// <summary>
    /// Get itemized list of files scanned by a scanner person or on a date with Index Number, File Name, Pages, Zone, Block, etc.
    /// </summary>
    [HttpGet("reports/scanned-by-stats/files")]
    [ProducesResponseType(typeof(ScannedFilesPagedResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetScannedFileList(
        [FromQuery] string? scanBy = null,
        [FromQuery] DateTime? scanDate = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var result = await _reportService.GetScannedFileListAsync(
            scanBy, scanDate, fromDate, toDate, search, page, pageSize, createdBy: null, ct: ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/report-failed",
                title: "Report Generation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Export itemized list of files scanned to Excel (.xlsx).
    /// </summary>
    [HttpGet("reports/scanned-by-stats/files/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportScannedFileList(
        [FromQuery] string? scanBy = null,
        [FromQuery] DateTime? scanDate = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var bytes = await _reportService.ExportScannedFilesToExcelAsync(
            scanBy, scanDate, fromDate, toDate, search, createdBy: null, ct: ct);

        var safePrefix = string.IsNullOrWhiteSpace(scanBy) ? "All" : string.Concat(scanBy.Split(Path.GetInvalidFileNameChars())).Replace(" ", "_");
        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"Scanned_Files_{safePrefix}_{DateTime.UtcNow:dd-MM-yyyy}.xlsx");
    }
}
