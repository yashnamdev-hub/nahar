using System.Security.Claims;
using MC.DMS.Domain.Enums;
using MC.DMS.Domain.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

[ApiController]
[Route("api/v1/document-index")]
[Authorize]
public class DocumentIndexController : ControllerBase
{
    private readonly IDocumentIndexRepository _documentIndexRepository;
    private readonly MC.DMS.Application.Services.IDocumentIndexExcelService _documentIndexExcelService;
    private readonly ILogger<DocumentIndexController> _logger;

    public DocumentIndexController(
        IDocumentIndexRepository documentIndexRepository,
        MC.DMS.Application.Services.IDocumentIndexExcelService documentIndexExcelService,
        ILogger<DocumentIndexController> logger)
    {
        _documentIndexRepository = documentIndexRepository;
        _documentIndexExcelService = documentIndexExcelService;
        _logger = logger;
    }

    /// <summary>
    /// Downloads the official Excel (.xlsx) template for bulk Document Index creation with preconfigured columns and lookup guide.
    /// </summary>
    [HttpGet("template")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> DownloadTemplate(CancellationToken ct)
    {
        try
        {
            var bytes = await _documentIndexExcelService.GenerateTemplateAsync(ct);
            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Document_Index_Bulk_Import_Template_{DateTime.UtcNow:yyyyMMdd}.xlsx");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate Document Index Excel template.");
            return Problem(
                detail: "An error occurred while generating the Excel template.",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// Uploads an Excel (.xlsx) sheet to bulk create document indices with validation against live master names and file numbers.
    /// </summary>
    [HttpPost("bulk-import")]
    [RequestSizeLimit(100L * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 100L * 1024 * 1024, ValueLengthLimit = int.MaxValue)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(MC.DMS.Application.Services.DocumentIndexBulkImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> BulkImport([FromForm] IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Validation Failed",
                Detail = "Please upload a valid Excel (.xlsx) file.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext != ".xlsx" && ext != ".xls")
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid File Format",
                Detail = "Only Excel spreadsheet files (.xlsx, .xls) are accepted.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var (userId, roleId) = ExtractUserClaimsWithRole();

        // Enforce strict Role ID authorization: Supervisor (9) and Super Admin (1) ONLY
        if (roleId != (int)UserRole.Supervisor && roleId != (int)UserRole.SuperAdmin)
        {
            _logger.LogWarning("Unauthorized document index bulk import attempt by User {UserId} with RoleId {RoleId}", userId, roleId);
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Forbidden",
                Detail = "Physical document indexing is restricted to Supervisor and Super Admin roles only.",
                Status = StatusCodes.Status403Forbidden
            });
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await _documentIndexExcelService.ImportExcelAsync(stream, userId, ct);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Bulk import failed for file {FileName}", file.FileName);
            return Problem(
                detail: $"Failed to process Excel import: {ex.Message}",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// Exports filtered DocumentIndex records to a formatted Excel (.xlsx) workbook with strict DD-MM-YYYY date formatting.
    /// </summary>
    [HttpGet("export-excel")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportRegistryExcel(
        [FromQuery] string? search = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] int? year = null,
        [FromQuery] bool? pendingUploadOnly = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int? createdBy = null,
        [FromQuery] int? wardId = null,
        [FromQuery] bool simpleScannedByOnly = false,
        CancellationToken ct = default)
    {
        try
        {
            var (userId, roleId) = ExtractUserClaimsWithRole();
            int? effectiveCreatedBy = createdBy;
            if (roleId == (int)UserRole.Supervisor && roleId != (int)UserRole.SuperAdmin)
            {
                effectiveCreatedBy = userId;
            }

            var bytes = await _documentIndexExcelService.ExportRegistryExcelAsync(
                searchText: search,
                departmentId: departmentId,
                categoryId: categoryId,
                year: year,
                pendingUploadOnly: pendingUploadOnly,
                fromDate: fromDate,
                toDate: toDate,
                createdBy: effectiveCreatedBy,
                wardId: wardId,
                simpleScannedByOnly: simpleScannedByOnly,
                ct: ct);

            var fileName = simpleScannedByOnly
                ? $"Scanned_By_Report_{DateTime.UtcNow:dd-MM-yyyy}.xlsx"
                : $"Physical_Intake_Scan_Report_{DateTime.UtcNow:dd-MM-yyyy}.xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to export document index registry to Excel.");
            return Problem(
                detail: "An error occurred while exporting the Physical Intake & Scan Report.",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// Creates a new document index entry (Supervisor Physical Document Intake).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(DocumentIndexResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CreateIndex([FromBody] CreateDocumentIndexRequestDto request, CancellationToken ct)
    {
        if (request is null)
            return BadRequest(new ProblemDetails { Detail = "Request body cannot be null." });

        if (string.IsNullOrWhiteSpace(request.FileNumber))
            return BadRequest(new ProblemDetails { Detail = "File number is required." });

        if (request.DepartmentId <= 0)
            return BadRequest(new ProblemDetails { Detail = "Valid department is required." });

        if (!request.ZoneId.HasValue || request.ZoneId.Value <= 0)
            return BadRequest(new ProblemDetails { Detail = "Company Name is required." });

        if (!request.WardId.HasValue || request.WardId.Value <= 0)
            return BadRequest(new ProblemDetails { Detail = "Location is required." });

        if (!request.CategoryId.HasValue || request.CategoryId.Value <= 0)
            return BadRequest(new ProblemDetails { Detail = "Category is required." });

        if (!request.SubCategoryId.HasValue || request.SubCategoryId.Value <= 0)
            return BadRequest(new ProblemDetails { Detail = "Sub-Category is required." });

        var currentYear = DateTimeOffset.UtcNow.Year;
        if (request.Year.HasValue && (request.Year.Value > currentYear || request.Year.Value < 1900))
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Validation Failed",
                Detail = $"Document Year cannot be greater than current year ({currentYear}).",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var todayDate = DateTimeOffset.UtcNow.Date;
        if (request.DocReceivedDate.HasValue && request.DocReceivedDate.Value.Date > todayDate)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Validation Failed",
                Detail = "Physical Received Date cannot be greater than calendar date (today).",
                Status = StatusCodes.Status400BadRequest
            });
        }

        if (request.DocReturnDate.HasValue && request.DocReturnDate.Value.Date < todayDate.AddDays(-1))
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Validation Failed",
                Detail = "Expected / Actual Return Date cannot be less than calendar date (today).",
                Status = StatusCodes.Status400BadRequest
            });
        }

        if (!string.IsNullOrWhiteSpace(request.ScanBy) && request.ScanBy.Trim().Length > 150)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Validation Failed",
                Detail = "Scan By cannot exceed 150 characters.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        if (request.ScanDate.HasValue && request.ScanDate.Value.Date > todayDate)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Validation Failed",
                Detail = "Scan Date cannot be greater than calendar date (today).",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var (userId, roleId) = ExtractUserClaimsWithRole();

        // Enforce strict Role ID authorization: Supervisor (9) and Super Admin (1) ONLY
        if (roleId != (int)UserRole.Supervisor && roleId != (int)UserRole.SuperAdmin)
        {
            _logger.LogWarning("Unauthorized document index creation attempt by User {UserId} with RoleId {RoleId}", userId, roleId);
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Forbidden",
                Detail = "Physical document indexing is restricted to Supervisor and Super Admin roles only.",
                Status = StatusCodes.Status403Forbidden
            });
        }

        try
        {
            var command = new CreateDocumentIndexCommand(
                FileNumber: request.FileNumber.Trim(),
                FileName: string.IsNullOrWhiteSpace(request.FileName) ? string.Empty : request.FileName.Trim(),
                DepartmentId: request.DepartmentId,
                CategoryId: request.CategoryId is > 0 ? request.CategoryId : null,
                SubCategoryId: request.SubCategoryId is > 0 ? request.SubCategoryId : null,
                CreatedBy: userId,
                Year: request.Year ?? DateTimeOffset.UtcNow.Year,
                ZoneId: request.ZoneId,
                WardId: request.WardId,
                DocReceivedDate: request.DocReceivedDate ?? DateTimeOffset.UtcNow,
                DocReturnDate: request.DocReturnDate,
                ScanBy: string.IsNullOrWhiteSpace(request.ScanBy) ? null : request.ScanBy.Trim(),
                ScanDate: request.ScanDate
            );

            var result = await _documentIndexRepository.InsertAsync(command, ct);
            return Created($"/api/v1/document-index/{result.DocIndexId}", result);
        }
        catch (Exception ex) when (ex.Message.Contains("already indexed", StringComparison.OrdinalIgnoreCase) ||
                                  ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://mc-ludhiana-dms.gov.in/errors/duplicate-file-number",
                Title = "Duplicate File Number",
                Detail = ex.Message,
                Status = StatusCodes.Status409Conflict
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create document index for FileNumber: {FileNumber}", request.FileNumber);
            return Problem(
                detail: ex.Message,
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// Retrieves paginated list of DocumentIndex entries.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedDocumentIndexResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPaged(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] int? year = null,
        [FromQuery] bool? pendingUploadOnly = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int? createdBy = null,
        [FromQuery] int? wardId = null,
        CancellationToken ct = default)
    {
        try
        {
            var (userId, roleId) = ExtractUserClaimsWithRole();

            // If the logged in user is a Supervisor (Role 9), they only see documents indexed by them.
            // Super Admin (Role 1), Maker (Role 2/10), or Checker (Role 3/11) can view all or filter by createdBy.
            int? effectiveCreatedBy = createdBy;
            if (roleId == (int)UserRole.Supervisor && roleId != (int)UserRole.SuperAdmin)
            {
                effectiveCreatedBy = userId;
            }

            var (records, totalCount) = await _documentIndexRepository.GetPagedAsync(
                page, pageSize, search, departmentId, categoryId, year, pendingUploadOnly, fromDate, toDate, effectiveCreatedBy, wardId: wardId, ct: ct);

            return Ok(new PagedDocumentIndexResponse(records, totalCount, page, pageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch document indexes.");
            return Problem(
                detail: "An error occurred while fetching document indexes.",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// Retrieves Supervisor Dashboard KPI metrics.
    /// </summary>
    [HttpGet("kpis")]
    [ProducesResponseType(typeof(DocumentIndexKpiResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetKpis(CancellationToken ct)
    {
        try
        {
            var (userId, _) = ExtractUserClaimsWithRole();
            var kpis = await _documentIndexRepository.GetKpisAsync(userId > 0 ? userId : null, ct);
            return Ok(kpis);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch document index KPIs.");
            return Problem(
                detail: "An error occurred while fetching document index KPIs.",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// Retrieves autocomplete suggestions for File Numbers created by Supervisor.
    /// </summary>
    [HttpGet("suggestions")]
    [ProducesResponseType(typeof(IReadOnlyList<DocumentIndexSuggestionRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSuggestions(
        [FromQuery] string? query = null,
        [FromQuery] int top = 10,
        CancellationToken ct = default)
    {
        try
        {
            var results = await _documentIndexRepository.GetSuggestionsAsync(query, top, ct);
            return Ok(results);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch file number suggestions.");
            return Problem(
                detail: "An error occurred while fetching file number suggestions.",
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// Updates the return date for an indexed physical document.
    /// </summary>
    [HttpPatch("{id:int}/return-date")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateReturnDate(
        [FromRoute] int id,
        [FromBody] UpdateReturnDateRequestDto request,
        CancellationToken ct)
    {
        if (request is null)
            return BadRequest(new ProblemDetails { Detail = "Request body cannot be null." });

        var todayDate = DateTimeOffset.UtcNow.Date;
        if (request.ReturnDate.Date < todayDate.AddDays(-1))
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Validation Failed",
                Detail = "Return Date cannot be less than calendar date (today).",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var (userId, roleId) = ExtractUserClaimsWithRole();

        // Enforce strict Role ID authorization: Supervisor (9) and Super Admin (1) ONLY
        if (roleId != (int)UserRole.Supervisor && roleId != (int)UserRole.SuperAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Forbidden",
                Detail = "Return date updates are restricted to Supervisor and Super Admin roles only.",
                Status = StatusCodes.Status403Forbidden
            });
        }

        try
        {
            var isSuperAdmin = (roleId == (int)UserRole.SuperAdmin);
            var success = await _documentIndexRepository.UpdateReturnDateAsync(id, request.ReturnDate, userId, isSuperAdmin, ct);
            if (!success)
                return NotFound(new ProblemDetails { Detail = $"Document index with ID {id} not found." });

            return Ok(new { Message = "Return date updated successfully." });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Return Operation Not Permitted",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update return date for DocumentIndex ID: {Id}", id);
            return Problem(
                detail: ex.Message,
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>
    /// Soft-deletes a physical document index entry created by supervisor.
    /// </summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteIndex([FromRoute] int id, CancellationToken ct)
    {
        var (userId, roleId) = ExtractUserClaimsWithRole();

        // Enforce strict Role ID authorization: Supervisor (9) and Super Admin (1) ONLY
        if (roleId != (int)UserRole.Supervisor && roleId != (int)UserRole.SuperAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Forbidden",
                Detail = "Deleting a document index is restricted to Supervisor and Super Admin roles only.",
                Status = StatusCodes.Status403Forbidden
            });
        }

        try
        {
            var isSuperAdmin = (roleId == (int)UserRole.SuperAdmin);
            var (success, message) = await _documentIndexRepository.DeleteAsync(id, userId, isSuperAdmin, ct);
            if (!success)
            {
                return BadRequest(new ProblemDetails
                {
                    Title = "Delete Failed",
                    Detail = message,
                    Status = StatusCodes.Status400BadRequest
                });
            }

            return Ok(new { Message = message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete DocumentIndex ID: {Id}", id);
            return Problem(
                detail: ex.Message,
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    private (int UserId, int RoleId) ExtractUserClaimsWithRole()
    {
        var sub = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        int.TryParse(sub, out var userId);

        var roleClaim = User.FindFirst("role")?.Value ?? User.FindFirst(ClaimTypes.Role)?.Value;
        int.TryParse(roleClaim, out var roleId);

        return (userId, roleId);
    }
}

public sealed record CreateDocumentIndexRequestDto
{
    public string FileNumber { get; init; } = string.Empty;
    public string? FileName { get; init; }
    public int DepartmentId { get; init; }
    public int? CategoryId { get; init; }
    public int? SubCategoryId { get; init; }
    public int? Year { get; init; }
    public int? ZoneId { get; init; }
    public int? WardId { get; init; }
    public DateTimeOffset? DocReceivedDate { get; init; }
    public DateTimeOffset? DocReturnDate { get; init; }
    public string? ScanBy { get; init; }
    public DateTimeOffset? ScanDate { get; init; }
}

public sealed record UpdateReturnDateRequestDto
{
    public DateTimeOffset ReturnDate { get; init; }
}

public sealed record PagedDocumentIndexResponse(
    IReadOnlyList<DocumentIndexRecord> Items,
    int TotalCount,
    int Page,
    int PageSize
);
