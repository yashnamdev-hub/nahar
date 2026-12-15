using MC.DMS.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles merging multiple document files into a single PDF output.
/// Requirements: 23.1, 23.2, 23.3, 23.4
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class MergeController : ControllerBase
{
    private readonly IDocumentService _documentService;
    private readonly ILogger<MergeController> _logger;

    public MergeController(IDocumentService documentService, ILogger<MergeController> logger)
    {
        _documentService = documentService;
        _logger = logger;
    }

    /// <summary>
    /// Merge multiple documents into a single PDF. Accepts an ordered list of document IDs.
    /// Supports reordering via the order of IDs in the request array.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(MergeFilesResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MergeFiles(
        [FromBody] MergeFilesRequestDto request,
        CancellationToken ct)
    {
        var userId = ExtractUserId();

        // Validate request
        if (request.DocumentIds is null || request.DocumentIds.Length < 2)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "At least 2 document IDs are required for merging.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.DocumentIds.Length > 50)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "A maximum of 50 documents can be merged in a single operation.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        _logger.LogInformation(
            "Merge files requested by user {UserId}: {Count} documents",
            userId, request.DocumentIds.Length);

        var result = await _documentService.MergeFilesAsync(request.DocumentIds, userId, request.OutputTitle, ct);

        if (result.IsFailure)
        {
            if (result.Error!.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                    title: "Document Not Found",
                    detail: result.Error,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/merge-failed",
                title: "Merge Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new MergeFilesResponseDto(
            result.Value.MergedDocumentId,
            result.Value.StorageKey,
            result.Value.FileSizeBytes);

        return Ok(response);
    }

    // ─── Helper Methods ───────────────────────────────────────────────────────────

    private int ExtractUserId()
    {
        var userIdClaim = User.FindFirst("sub")?.Value;
        if (!int.TryParse(userIdClaim, out var userId))
        {
            throw new UnauthorizedAccessException("User identity could not be resolved from token.");
        }

        return userId;
    }
}

// ─── Request/Response DTOs ──────────────────────────────────────────────────────

/// <summary>
/// Request DTO for merging multiple files into a single PDF.
/// </summary>
public sealed record MergeFilesRequestDto
{
    /// <summary>
    /// Ordered array of document IDs to merge. The order determines page sequence in the output PDF.
    /// </summary>
    public int[] DocumentIds { get; init; } = Array.Empty<int>();

    /// <summary>
    /// Optional title for the merged output document. Defaults to "Merged_{timestamp}".
    /// </summary>
    public string? OutputTitle { get; init; }
}

/// <summary>
/// Response DTO for a successful merge operation.
/// </summary>
public sealed record MergeFilesResponseDto(
    int MergedDocumentId,
    string StorageKey,
    long FileSizeBytes);
