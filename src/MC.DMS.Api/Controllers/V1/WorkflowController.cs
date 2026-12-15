using MC.DMS.Application.Services;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles document approval workflows including submission, approval, rejection,
/// bulk approval, and pending approval queries.
/// All endpoints require authentication and are role-scoped based on JWT claims.
/// Requirements: 14.1, 14.4, 14.5, 14.6
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class WorkflowController : ControllerBase
{
    private readonly IWorkflowService _workflowService;
    private readonly ILogger<WorkflowController> _logger;
    private const int MinRoleLevelForBulkApproval = 3;

    public WorkflowController(IWorkflowService workflowService, ILogger<WorkflowController> logger)
    {
        _workflowService = workflowService;
        _logger = logger;
    }

    /// <summary>
    /// Submit a document for approval. Creates an approval request with a workflow step chain
    /// and notifies the first approver.
    /// </summary>
    [HttpPost("submit")]
    [ProducesResponseType(typeof(SubmitForApprovalResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Submit([FromBody] SubmitForApprovalRequestDto request, CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();

        _logger.LogInformation(
            "Workflow submission initiated by user {UserId} for document {DocumentId}",
            userId, request.DocumentId);

        var result = await _workflowService.SubmitForApprovalAsync(
            request.DocumentId, userId, request.ApproverIds.ToList(), request.SlaDeadline, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Workflow submission failed for document {DocumentId}: {Error}",
                request.DocumentId, result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/workflow-submit-failed",
                title: "Submission Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new SubmitForApprovalResponseDto(result.Value);

        return CreatedAtAction(
            nameof(GetPendingApprovals),
            new { },
            response);
    }

    /// <summary>
    /// Approve the current step of a workflow. If this is the final step, the document
    /// status is updated to Active and the submitter is notified.
    /// </summary>
    [HttpPost("{id:int}/approve")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Approve(int id, [FromBody] ApproveRequestDto request, CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();

        _logger.LogInformation(
            "Approval action by user {UserId} for approval request {ApprovalRequestId}",
            userId, id);

        var result = await _workflowService.ApproveDocumentAsync(id, userId, request.Comments, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Approval failed for request {ApprovalRequestId}: {Error}",
                id, result.Error);

            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Approval Request Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            if (result.Error.Contains("not the assigned approver", StringComparison.OrdinalIgnoreCase)
                || result.Error.Contains("permission", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                    title: "Access Denied",
                    detail: result.Error,
                    statusCode: StatusCodes.Status403Forbidden);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/approval-failed",
                title: "Approval Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Reject a document in the workflow with mandatory comments.
    /// Updates the document status to Returned and notifies the submitter.
    /// </summary>
    [HttpPost("{id:int}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reject(int id, [FromBody] RejectRequestDto request, CancellationToken ct)
    {
        var (userId, _, _) = ExtractUserClaims();

        if (string.IsNullOrWhiteSpace(request.Comments))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "Rejection comments are mandatory.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        _logger.LogInformation(
            "Rejection action by user {UserId} for approval request {ApprovalRequestId}",
            userId, id);

        var result = await _workflowService.RejectDocumentAsync(id, userId, request.Comments!, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Rejection failed for request {ApprovalRequestId}: {Error}",
                id, result.Error);

            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Approval Request Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            if (result.Error.Contains("not the assigned approver", StringComparison.OrdinalIgnoreCase)
                || result.Error.Contains("permission", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                    title: "Access Denied",
                    detail: result.Error,
                    statusCode: StatusCodes.Status403Forbidden);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/rejection-failed",
                title: "Rejection Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Bulk-approve multiple documents in a single action.
    /// Requires Department_Head role (level 3) or above.
    /// </summary>
    [HttpPost("bulk-approve")]
    [ProducesResponseType(typeof(BulkApproveResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> BulkApprove([FromBody] BulkApproveRequestDto request, CancellationToken ct)
    {
        var (userId, _, _, roleLevel) = ExtractUserClaimsWithRole();

        // Enforce role-level check: must be Department_Head (3) or above
        if (roleLevel < MinRoleLevelForBulkApproval)
        {
            _logger.LogWarning(
                "Bulk approval denied for user {UserId} with role level {RoleLevel}. Minimum required: {MinLevel}",
                userId, roleLevel, MinRoleLevelForBulkApproval);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                title: "Insufficient Permissions",
                detail: "Bulk approval requires Department_Head role or above.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        if (request.ApprovalRequestIds is null || request.ApprovalRequestIds.Count == 0)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "At least one approval request ID is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        _logger.LogInformation(
            "Bulk approval initiated by user {UserId} for {Count} requests",
            userId, request.ApprovalRequestIds.Count);

        var result = await _workflowService.BulkApproveAsync(
            request.ApprovalRequestIds.ToList(), userId, request.Comments, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Bulk approval failed: {Error}", result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/bulk-approve-failed",
                title: "Bulk Approval Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new BulkApproveResponseDto
        {
            SucceededCount = result.Value.SucceededCount,
            FailedCount = result.Value.FailedCount,
            Failures = result.Value.Failures
        };

        return Ok(response);
    }

    /// <summary>
    /// Get a paged list of pending approvals assigned to the current user.
    /// </summary>
    [HttpGet("pending")]
    [ProducesResponseType(typeof(PagedResult<PendingApprovalDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetPendingApprovals(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var (userId, _, _) = ExtractUserClaims();

        // Clamp pagination values
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        _logger.LogDebug("Pending approvals requested by user {UserId}, page {Page}", userId, page);

        var result = await _workflowService.GetPendingApprovalsAsync(
            userId, new PaginationParams(page, pageSize), ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        // Map domain records to API DTOs
        var pagedResult = result.Value;
        var dtoItems = pagedResult.Items.Select(item => new PendingApprovalDto
        {
            ApprovalRequestId = item.ApprovalRequestId,
            DocumentId = item.DocumentId,
            DocumentTitle = item.DocumentTitle,
            SubmittedBy = item.SubmittedBy,
            SubmittedByName = item.SubmittedByName,
            StepNumber = item.StepNumber,
            TotalSteps = item.TotalSteps,
            SlaDeadline = item.SlaDeadline,
            CreatedAt = item.CreatedAt
        }).ToList();

        var response = new PagedResult<PendingApprovalDto>(
            dtoItems, pagedResult.TotalCount, pagedResult.Page, pagedResult.PageSize);

        return Ok(response);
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

    /// <summary>
    /// Extracts user claims including role level from the JWT token.
    /// Returns (UserId, ZoneId?, DepartmentId?, RoleLevel).
    /// RoleLevel defaults to 1 (Operator) if the claim is missing or invalid.
    /// </summary>
    private (int UserId, int? ZoneId, int? DepartmentId, int RoleLevel) ExtractUserClaimsWithRole()
    {
        var (userId, zoneId, departmentId) = ExtractUserClaims();

        // Extract role level from JWT claims
        var roleLevelClaim = User.FindFirst("role_level")?.Value;
        var roleLevel = 1; // Default: Operator
        if (int.TryParse(roleLevelClaim, out var parsedLevel) && parsedLevel >= 1 && parsedLevel <= 5)
        {
            roleLevel = parsedLevel;
        }

        return (userId, zoneId, departmentId, roleLevel);
    }
}

// ─── Request/Response DTOs ──────────────────────────────────────────────────────

/// <summary>
/// Request DTO for submitting a document for approval.
/// </summary>
public sealed record SubmitForApprovalRequestDto
{
    /// <summary>The document ID to submit for approval.</summary>
    public int DocumentId { get; init; }

    /// <summary>Ordered list of approver user IDs forming the approval chain.</summary>
    public IReadOnlyList<int> ApproverIds { get; init; } = Array.Empty<int>();

    /// <summary>Optional SLA deadline for the workflow.</summary>
    public DateTime? SlaDeadline { get; init; }
}

/// <summary>
/// Response DTO for successful workflow submission.
/// </summary>
public sealed record SubmitForApprovalResponseDto(int ApprovalRequestId);

/// <summary>
/// Request DTO for approving a workflow step.
/// </summary>
public sealed record ApproveRequestDto
{
    /// <summary>Optional comments from the approver.</summary>
    public string? Comments { get; init; }
}

/// <summary>
/// Request DTO for rejecting a workflow step (comments are mandatory).
/// </summary>
public sealed record RejectRequestDto
{
    /// <summary>Mandatory rejection comments explaining the reason.</summary>
    public string? Comments { get; init; }
}

/// <summary>
/// Request DTO for bulk approval of multiple workflow items.
/// </summary>
public sealed record BulkApproveRequestDto
{
    /// <summary>List of approval request IDs to approve.</summary>
    public IReadOnlyList<int> ApprovalRequestIds { get; init; } = Array.Empty<int>();

    /// <summary>Optional comments applied to all approvals.</summary>
    public string? Comments { get; init; }
}

/// <summary>
/// Response DTO for bulk approval results showing success/failure counts.
/// </summary>
public sealed record BulkApproveResponseDto
{
    /// <summary>Number of documents successfully approved.</summary>
    public int SucceededCount { get; init; }

    /// <summary>Number of documents that failed approval.</summary>
    public int FailedCount { get; init; }

    /// <summary>Details of failures (approval request ID → error message).</summary>
    public IReadOnlyDictionary<int, string> Failures { get; init; } = new Dictionary<int, string>();
}

/// <summary>
/// DTO representing a pending approval item for the current user.
/// </summary>
public sealed record PendingApprovalDto
{
    /// <summary>Approval request ID.</summary>
    public int ApprovalRequestId { get; init; }

    /// <summary>Document ID under review.</summary>
    public int DocumentId { get; init; }

    /// <summary>Document title.</summary>
    public string DocumentTitle { get; init; } = string.Empty;

    /// <summary>User who submitted the document.</summary>
    public int SubmittedBy { get; init; }

    /// <summary>Full name of the submitter.</summary>
    public string SubmittedByName { get; init; } = string.Empty;

    /// <summary>The step number this approver is assigned to.</summary>
    public int StepNumber { get; init; }

    /// <summary>Total steps in the approval chain.</summary>
    public int TotalSteps { get; init; }

    /// <summary>SLA deadline for this approval (if configured).</summary>
    public DateTime? SlaDeadline { get; init; }

    /// <summary>When the approval request was created.</summary>
    public DateTime CreatedAt { get; init; }
}
