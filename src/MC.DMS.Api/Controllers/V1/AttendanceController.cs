using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Application.Services;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles attendance tracking derived from login_history.
/// Provides date-wise attendance records and "Present Today" count.
/// Requirements: 22.1, 22.2, 22.3, 22.4
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class AttendanceController : ControllerBase
{
    private readonly IAttendanceService _attendanceService;
    private readonly ILogger<AttendanceController> _logger;

    public AttendanceController(IAttendanceService attendanceService, ILogger<AttendanceController> logger)
    {
        _attendanceService = attendanceService;
        _logger = logger;
    }

    /// <summary>
    /// Get attendance records with date filtering. Login-based attendance derived from login_history.
    /// Zonal_Admin sees all staff in their zone; Super_Admin sees all zones.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AttendanceRecord>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetAttendance(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] DateTime? date = null,
        CancellationToken ct = default)
    {
        var (userId, zoneId, departmentId) = ExtractUserClaims();

        var result = await _attendanceService.GetAttendanceAsync(
            new PaginationParams(page, pageSize), date, userId, zoneId, departmentId, ct);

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
    /// Get the count of unique users who have logged in today.
    /// Used for the dashboard "Present Today" card.
    /// </summary>
    [HttpGet("present-today")]
    [ProducesResponseType(typeof(PresentTodayResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetPresentToday(CancellationToken ct)
    {
        var (userId, zoneId, departmentId) = ExtractUserClaims();

        var result = await _attendanceService.GetPresentTodayAsync(userId, zoneId, departmentId, ct);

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
}
