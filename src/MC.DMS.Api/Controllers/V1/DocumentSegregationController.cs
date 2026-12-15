using Hangfire;
using MC.DMS.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Super-Admin endpoints to preview, trigger, and monitor Zone/Block/Date
/// folder segregation for existing uploaded documents.
/// </summary>
[ApiController]
[Route("api/v1/admin/documents")]
[Authorize]
public class DocumentSegregationController : ControllerBase
{
    private readonly IDocumentSegregationService _segregationService;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IBackgroundJobClient? _backgroundJobClient;
    private readonly ILogger<DocumentSegregationController> _logger;

    public DocumentSegregationController(
        IDocumentSegregationService segregationService,
        IServiceScopeFactory scopeFactory,
        ILogger<DocumentSegregationController> logger,
        IBackgroundJobClient? backgroundJobClient = null)
    {
        _segregationService = segregationService;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _backgroundJobClient = backgroundJobClient;
    }

    /// <summary>
    /// Previews how many existing documents are pending folder segregation vs already segregated.
    /// Does not modify any files or database records.
    /// </summary>
    [HttpGet("segregate-folders/preview")]
    [ProducesResponseType(typeof(DocumentSegregationPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> PreviewSegregation(CancellationToken ct)
    {
        if (!IsSuperAdmin())
            return ForbiddenResponse();

        var preview = await _segregationService.GetPreviewAsync(ct);
        return Ok(preview);
    }

    /// <summary>
    /// Gets the live progress / latest execution status of the folder segregation job.
    /// </summary>
    [HttpGet("segregate-folders/status")]
    [ProducesResponseType(typeof(DocumentSegregationStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public IActionResult GetSegregationStatus()
    {
        if (!IsSuperAdmin())
            return ForbiddenResponse();

        return Ok(_segregationService.GetStatus());
    }

    /// <summary>
    /// Triggers the idempotent background segregation job ("single button") to move all
    /// existing uploaded files into {Zone}/{Block}/{DD__MM__YYYY}/ folders and update DB paths.
    /// </summary>
    [HttpPost("segregate-folders")]
    [ProducesResponseType(typeof(StartSegregationResponseDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public IActionResult StartSegregation()
    {
        if (!IsSuperAdmin())
            return ForbiddenResponse();

        var userId = ExtractUserId();
        var current = _segregationService.GetStatus();
        if (current.State == "Running")
        {
            return Accepted(new StartSegregationResponseDto(
                Started: false,
                JobId: null,
                Status: current));
        }

        string? jobId = null;
        if (_backgroundJobClient is not null)
        {
            jobId = _backgroundJobClient.Enqueue<IDocumentSegregationService>(
                svc => svc.ExecuteSegregationAsync(userId, CancellationToken.None));
            _logger.LogInformation("Enqueued Hangfire folder segregation job {JobId} by SuperAdmin {UserId}.", jobId, userId);
        }
        else
        {
            _logger.LogInformation("Starting background task folder segregation by SuperAdmin {UserId} (Hangfire not registered).", userId);
            _ = Task.Run(async () =>
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var svc = scope.ServiceProvider.GetRequiredService<IDocumentSegregationService>();
                await svc.ExecuteSegregationAsync(userId, CancellationToken.None);
            });
        }

        return Accepted(new StartSegregationResponseDto(
            Started: true,
            JobId: jobId,
            Status: _segregationService.GetStatus()));
    }

    private IActionResult ForbiddenResponse() => Problem(
        type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",
        title: "Access Denied",
        detail: "Document folder segregation requires Super Admin privileges.",
        statusCode: StatusCodes.Status403Forbidden);

    private int ExtractUserId()
    {
        var userIdClaim = User.FindFirst("sub")?.Value;
        return int.TryParse(userIdClaim, out var userId) ? userId : 0;
    }

    private bool IsSuperAdmin()
    {
        var roleClaim = User.FindFirst("role")?.Value
            ?? User.FindFirst("role_id")?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        if (!string.IsNullOrWhiteSpace(roleClaim))
        {
            var normalized = roleClaim.Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "");
            if (normalized == "superadmin" || normalized == "1")
                return true;
        }

        return User.IsInRole("Super_Admin") || User.IsInRole("SuperAdmin");
    }
}

public sealed record StartSegregationResponseDto(
    bool Started,
    string? JobId,
    DocumentSegregationStatusDto Status);
