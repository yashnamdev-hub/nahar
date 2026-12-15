using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles deed register CRUD and search operations.
/// All endpoints require authentication and are role-scoped based on JWT claims.
/// Requirements: 9.1, 9.2, 9.5
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class DeedController : ControllerBase
{
    private readonly IDeedService _deedService;
    private readonly ILogger<DeedController> _logger;

    public DeedController(IDeedService deedService, ILogger<DeedController> logger)
    {
        _deedService = deedService;
        _logger = logger;
    }

    /// <summary>
    /// Get a paged list of deed records with optional search by deed number, grantor, or grantee.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<DeedRecordEntry>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetDeeds(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var (_, zoneId, _) = ExtractUserClaims();

        _logger.LogInformation(
            "Deed register queried: search='{Search}', page={Page}, pageSize={PageSize}",
            search, page, pageSize);

        var result = await _deedService.GetDeedsAsync(
            new PaginationParams(page, pageSize), search, zoneId, ct);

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
    /// Create a new deed record with optional attached documents.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(CreateDeedResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> CreateDeed(
        [FromBody] CreateDeedRequestDto request,
        CancellationToken ct)
    {
        var (userId, zoneId, _) = ExtractUserClaims();

        _logger.LogInformation(
            "Deed record creation requested by user {UserId}: DeedNo='{DeedNumber}'",
            userId, request.DeedNumber);

        var result = await _deedService.CreateDeedRecordAsync(
            request.DeedNumber, request.GrantorName, request.GranteeName,
            request.RecordedDate.ToDateTime(TimeOnly.MinValue), request.BookNumber, request.PageNumber,
            request.PropertyDescription, request.ZoneId ?? zoneId ?? 0, request.WardId,
            userId, request.DocumentIds?.ToList() ?? [], ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/deed-creation-failed",
                title: "Deed Creation Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new CreateDeedResponseDto(result.Value);

        return CreatedAtAction(nameof(GetDeeds), null, response);
    }

    // ─── Helper Methods ───────────────────────────────────────────────────────────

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

// ─── Request/Response DTOs ──────────────────────────────────────────────────────

/// <summary>
/// Request DTO for creating a new deed record.
/// </summary>
public sealed record CreateDeedRequestDto
{
    /// <summary>Unique deed number (required).</summary>
    public string DeedNumber { get; init; } = string.Empty;

    /// <summary>Grantor (seller) name (required).</summary>
    public string GrantorName { get; init; } = string.Empty;

    /// <summary>Grantee (buyer) name (required).</summary>
    public string GranteeName { get; init; } = string.Empty;

    /// <summary>Date the deed was recorded (required).</summary>
    public DateOnly RecordedDate { get; init; }

    /// <summary>Book number (optional).</summary>
    public string? BookNumber { get; init; }

    /// <summary>Page number (optional).</summary>
    public string? PageNumber { get; init; }

    /// <summary>Property description (optional).</summary>
    public string? PropertyDescription { get; init; }

    /// <summary>Zone ID (optional, defaults to caller's zone).</summary>
    public int? ZoneId { get; init; }

    /// <summary>Ward ID (optional).</summary>
    public int? WardId { get; init; }

    /// <summary>Document IDs to attach to this deed (optional).</summary>
    public IReadOnlyList<int>? DocumentIds { get; init; }
}

/// <summary>
/// Response DTO for successful deed record creation.
/// </summary>
public sealed record CreateDeedResponseDto(int DeedId);
