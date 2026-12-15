using MC.DMS.Application.Services;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles full-text search and auto-complete suggestions.
/// Routes to ElasticSearch with automatic fallback to PostgreSQL tsvector when ES is unavailable.
/// All endpoints require authentication and are role-scoped based on JWT claims.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class SearchController : ControllerBase
{
    private readonly ISearchService _searchService;
    private readonly ILogger<SearchController> _logger;

    public SearchController(ISearchService searchService, ILogger<SearchController> logger)
    {
        _searchService = searchService;
        _logger = logger;
    }

    /// <summary>
    /// Full-text search across all document content including OCR-extracted text.
    /// Supports filters (category, status, file type, date range), sort (relevance, date, title), and pagination.
    /// Results are scoped by the caller's role/zone/department.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(SearchResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Search(
        [FromQuery] string? q = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? fileType = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] string sortBy = "relevance",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "Search query parameter 'q' is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        // Clamp pagination values to reasonable bounds
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // Validate sort option
        var validSortOptions = new[] { "relevance", "date", "title" };
        if (!validSortOptions.Contains(sortBy, StringComparer.OrdinalIgnoreCase))
        {
            sortBy = "relevance";
        }

        var (_, zoneId, departmentId) = ExtractUserClaims();

        _logger.LogInformation(
            "Full-text search requested: query='{Query}', category={Category}, status={Status}, fileType={FileType}, sort={Sort}, page={Page}",
            q, categoryId, status, fileType, sortBy, page);

        var result = await _searchService.FullTextSearchAsync(
            q!, categoryId, status, fileType, fromDate, toDate, sortBy,
            new PaginationParams(page, pageSize), zoneId, departmentId, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Search failed: {Error}", result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/search-failed",
                title: "Search Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var pagedResult = result.Value;

        var response = new SearchResponseDto
        {
            TotalCount = pagedResult.TotalCount,
            Page = pagedResult.Page,
            PageSize = pagedResult.PageSize,
            TotalPages = pagedResult.TotalPages,
            HasPreviousPage = pagedResult.HasPreviousPage,
            HasNextPage = pagedResult.HasNextPage,
            SortBy = sortBy,
            Results = pagedResult.Items.Select(hit => new SearchHitDto
            {
                DocumentId = hit.DocumentId,
                Title = hit.Title,
                Filename = hit.Filename,
                Category = hit.Category,
                Status = hit.Status,
                FileType = hit.FileType,
                FileSizeBytes = hit.FileSizeBytes,
                CreatedAt = hit.CreatedAt,
                Tags = hit.Tags,
                Highlight = hit.Highlight,
                Score = hit.Score
            }).ToList()
        };

        return Ok(response);
    }

    /// <summary>
    /// Auto-complete suggestions for partial search queries.
    /// Returns a list of document titles matching the partial input, scoped by the caller's role.
    /// </summary>
    [HttpGet("suggestions")]
    [ProducesResponseType(typeof(SearchSuggestionsResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetSuggestions(
        [FromQuery] string? q = null,
        [FromQuery] int maxResults = 10,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return Ok(new SearchSuggestionsResponseDto { Suggestions = Array.Empty<string>() });
        }

        // Clamp maxResults to reasonable bounds
        maxResults = Math.Clamp(maxResults, 1, 25);

        var (_, zoneId, departmentId) = ExtractUserClaims();

        _logger.LogDebug("Search suggestions requested: partial='{PartialText}', max={Max}", q, maxResults);

        var result = await _searchService.GetSuggestionsAsync(q!, maxResults, zoneId, departmentId, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Suggestions failed: {Error}", result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/suggestions-failed",
                title: "Suggestions Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new SearchSuggestionsResponseDto
        {
            Suggestions = result.Value
        };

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
}

// ─── Request/Response DTOs ──────────────────────────────────────────────────────

/// <summary>
/// Response DTO for full-text search results with pagination metadata.
/// </summary>
public sealed record SearchResponseDto
{
    /// <summary>Total number of matching documents.</summary>
    public long TotalCount { get; init; }

    /// <summary>Current page number.</summary>
    public int Page { get; init; }

    /// <summary>Page size.</summary>
    public int PageSize { get; init; }

    /// <summary>Total number of pages.</summary>
    public int TotalPages { get; init; }

    /// <summary>Whether a previous page exists.</summary>
    public bool HasPreviousPage { get; init; }

    /// <summary>Whether a next page exists.</summary>
    public bool HasNextPage { get; init; }

    /// <summary>Applied sort option (relevance, date, title).</summary>
    public string SortBy { get; init; } = "relevance";

    /// <summary>Search result items.</summary>
    public IReadOnlyList<SearchHitDto> Results { get; init; } = Array.Empty<SearchHitDto>();
}

/// <summary>
/// Individual search result item.
/// </summary>
public sealed record SearchHitDto
{
    /// <summary>Document ID.</summary>
    public int DocumentId { get; init; }

    /// <summary>Document title.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Original filename.</summary>
    public string Filename { get; init; } = string.Empty;

    /// <summary>Category name.</summary>
    public string? Category { get; init; }

    /// <summary>Document status (e.g., active, pending_review, archived).</summary>
    public string? Status { get; init; }

    /// <summary>File type/extension (e.g., pdf, docx, jpg).</summary>
    public string? FileType { get; init; }

    /// <summary>File size in bytes.</summary>
    public long FileSizeBytes { get; init; }

    /// <summary>Document creation date.</summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>Associated tags.</summary>
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    /// <summary>Highlighted content snippet with matching text marked.</summary>
    public string? Highlight { get; init; }

    /// <summary>Relevance score.</summary>
    public double Score { get; init; }
}

/// <summary>
/// Response DTO for search auto-complete suggestions.
/// </summary>
public sealed record SearchSuggestionsResponseDto
{
    /// <summary>List of suggested search terms.</summary>
    public IReadOnlyList<string> Suggestions { get; init; } = Array.Empty<string>();
}
