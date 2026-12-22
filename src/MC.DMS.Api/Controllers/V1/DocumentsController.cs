using System.Xml.Linq;

using MC.DMS.Application.Services;

using MC.DMS.Domain.Enums;

using MC.DMS.Domain.Interfaces;

using MC.DMS.Infrastructure.Security;

using MC.DMS.SharedKernel.Pagination;

using Microsoft.AspNetCore.Authorization;

using Microsoft.AspNetCore.Mvc;



namespace MC.DMS.Api.Controllers.V1;



/// <summary>

/// Handles document CRUD, upload, trash management, versioning, and sharing.

/// All endpoints require authentication and are role-scoped based on JWT claims.

/// </summary>

[ApiController]

[Route("api/v1/[controller]")]

[Authorize]

public class DocumentsController : ControllerBase

{

    private readonly IDocumentService _documentService;

    private readonly ILogger<DocumentsController> _logger;



    /// <summary>Maximum allowed file upload size: 2 GB.</summary>

    private const long MaxFileSizeBytes = 2048L * 1024 * 1024;



    private static readonly HashSet<string> AcceptedExtensions = new(StringComparer.OrdinalIgnoreCase)

    {

        ".pdf", ".jpg", ".jpeg", ".tiff", ".tif"

    };



    private readonly IFileSignatureValidator _fileSignatureValidator;

    private readonly MC.DMS.Domain.Options.DocumentUploadOptions _uploadOptions;

    private readonly IDocumentMetadataRepository _metadataRepository;

    private readonly IDocumentAuditService _documentAuditService;

    private readonly IDocumentIndexExcelService _documentIndexExcelService;



    public DocumentsController(

        IDocumentService documentService,

        IFileSignatureValidator fileSignatureValidator,

        Microsoft.Extensions.Options.IOptions<MC.DMS.Domain.Options.DocumentUploadOptions> uploadOptions,

        IDocumentMetadataRepository metadataRepository,

        IDocumentAuditService documentAuditService,

        IDocumentIndexExcelService documentIndexExcelService,

        ILogger<DocumentsController> logger)

    {

        _documentService = documentService;

        _fileSignatureValidator = fileSignatureValidator;

        _uploadOptions = uploadOptions.Value;

        _metadataRepository = metadataRepository;

        _documentAuditService = documentAuditService;

        _documentIndexExcelService = documentIndexExcelService;

        _logger = logger;

    }



    /// <summary>Get a paged list of documents with optional filters, role-scoped.</summary>

    [HttpGet]

    [ProducesResponseType(typeof(PagedResult<DocumentSummaryRecord>), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]

    public async Task<IActionResult> GetDocuments(

        [FromQuery] int page = 1,

        [FromQuery] int pageSize = 20,

        [FromQuery] int? categoryId = null,

        [FromQuery] string? status = null,

        [FromQuery] string? search = null,

        [FromQuery] string? fileType = null,

        [FromQuery] DateTime? fromDate = null,

        [FromQuery] DateTime? toDate = null,

        [FromQuery] int? uploadedBy = null,

        CancellationToken ct = default)

    {

        var (userId, zoneId, departmentId, roleId) = ExtractUserClaimsWithRole();



        // If caller is a Maker, automatically restrict document query to their uploaded files

        var effectiveUploadedBy = uploadedBy;

        if (roleId == (int)UserRole.AgencyMaker || roleId == (int)UserRole.DepartmentMaker)

        {

            effectiveUploadedBy = userId;

        }



        var result = await _documentService.GetDocumentsAsync(

            new PaginationParams(page, pageSize),

            categoryId, status, search, fileType, fromDate, toDate,

            userId, zoneId, departmentId, effectiveUploadedBy, ct);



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

    /// Export document registry and metadata into standardized XML format for data portability (RFP Req #25).

    /// </summary>

    [HttpGet("export/xml")]

    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> ExportDocumentsXml(

        [FromQuery] int? categoryId = null,

        [FromQuery] string? status = null,

        [FromQuery] string? search = null,

        [FromQuery] string? fileType = null,

        [FromQuery] DateTime? fromDate = null,

        [FromQuery] DateTime? toDate = null,

        [FromQuery] int maxRecords = 2000,

        CancellationToken ct = default)

    {

        var (userId, zoneId, departmentId, roleId) = ExtractUserClaimsWithRole();



        int? effectiveUploadedBy = null;

        if (roleId == (int)UserRole.AgencyMaker || roleId == (int)UserRole.DepartmentMaker)

        {

            effectiveUploadedBy = userId;

        }



        var result = await _documentService.GetDocumentsAsync(

            new PaginationParams(1, Math.Min(maxRecords, 5000)),

            categoryId, status, search, fileType, fromDate, toDate,

            userId, zoneId, departmentId, effectiveUploadedBy, ct);



        if (result.IsFailure)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/export-failed",

                title: "XML Export Failed",

                detail: result.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        var items = result.Value?.Items ?? Array.Empty<DocumentSummaryRecord>();



        var root = new XElement("DocumentRegisterExport",

            new XAttribute("generatedAt", DateTime.UtcNow.ToString("o")),

            new XAttribute("organization", "Nahar Developers"),

            new XAttribute("system", "Nahar Developers DMS"),

            new XAttribute("standard", "e-Governance Metadata and Data Standard (MDDS)"),

            new XAttribute("totalRecords", items.Count),

            new XElement("Documents",

                items.Select(d => new XElement("Document",

                    new XAttribute("id", d.Id),

                    new XElement("FileNumber", d.FileNumber ?? string.Empty),

                    new XElement("Title", d.Title ?? string.Empty),

                    new XElement("Filename", d.Filename ?? string.Empty),

                    new XElement("FileExtension", d.FileExtension ?? string.Empty),

                    new XElement("FileSizeBytes", d.FileSizeBytes),

                    new XElement("CategoryName", d.CategoryName ?? string.Empty),

                    new XElement("DigitizationStatus", d.DigitizationStatus ?? d.Status ?? string.Empty),

                    new XElement("Status", d.Status ?? string.Empty),

                    new XElement("UploaderName", d.UploaderName ?? string.Empty),

                    new XElement("UploadedBy", d.UploadedBy?.ToString() ?? string.Empty),

                    new XElement("TotalPages", d.TotalPages?.ToString() ?? string.Empty),

                    new XElement("ProcessedPages", d.ProcessedPages?.ToString() ?? string.Empty),

                    new XElement("CreatedAt", d.CreatedAt.ToString("o"))

                ))

            )

        );



        var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root);

        using var ms = new MemoryStream();

        using (var writer = System.Xml.XmlWriter.Create(ms, new System.Xml.XmlWriterSettings { Indent = true, Encoding = System.Text.Encoding.UTF8 }))

        {

            doc.Save(writer);

        }



        var fileName = $"MCL_DocumentRegister_Export_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xml";

        return File(ms.ToArray(), "application/xml", fileName);

    }



    /// <summary>Get a single document by ID with authorization check.</summary>

    [HttpGet("{id:int}")]

    [ProducesResponseType(typeof(DocumentRecord), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> GetDocument(int id, CancellationToken ct)

    {

        var (userId, zoneId, departmentId) = ExtractUserClaims();



        var result = await _documentService.GetDocumentByIdAsync(id, userId, zoneId, departmentId, ct);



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

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: result.Error,

                statusCode: StatusCodes.Status403Forbidden);

        }



        LogAuditAction(id, result.Value?.FileNumber, "DOC_VIEW", $"Viewed document metadata for '{result.Value?.Title}'.");

        return Ok(result.Value);

    }





    /// <summary>Download a document file by ID. Returns decrypted stream as file download attachment.</summary>

    [HttpGet("{id:int}/download")]

    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> DownloadDocument(int id, CancellationToken ct)

    {

        var (userId, zoneId, departmentId) = ExtractUserClaims();



        var result = await _documentService.GetDocumentFileAsync(id, userId, zoneId, departmentId, ct);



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

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: result.Error,

                statusCode: StatusCodes.Status403Forbidden);

        }



        LogAuditAction(id, result.Value.Filename, "DOC_DOWNLOAD", $"Downloaded document file '{result.Value.Filename}'.");

        return File(result.Value.FileStream, result.Value.MimeType, result.Value.Filename);

    }



    /// <summary>Stream document file content for inline browser viewing (PDF/Images/Text).</summary>

    [HttpGet("{id:int}/view")]

    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> ViewDocument(int id, CancellationToken ct)

    {

        var (userId, zoneId, departmentId) = ExtractUserClaims();



        var result = await _documentService.GetDocumentFileAsync(id, userId, zoneId, departmentId, ct);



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

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: result.Error,

                statusCode: StatusCodes.Status403Forbidden);

        }



        Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline")

        {

            FileName = result.Value.Filename

        }.ToString();



        LogAuditAction(id, result.Value.Filename, "DOC_VIEW", $"Viewed document inline '{result.Value.Filename}'.");

        return File(result.Value.FileStream, result.Value.MimeType);

    }



    /// <summary>

    /// Safe inline preview endpoint for TIFF/PDF/JPEG documents.

    /// Converts TIFF frames to PNG in-memory for browsers that do not natively render TIFF,

    /// without replacing or modifying the original TIFF stored in storage.

    /// </summary>

    [HttpGet("{id:int}/preview")]

    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> GetDocumentPreview(int id, CancellationToken ct)

    {

        var (userId, zoneId, departmentId) = ExtractUserClaims();



        var result = await _documentService.GetDocumentFileAsync(id, userId, zoneId, departmentId, ct);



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

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: result.Error,

                statusCode: StatusCodes.Status403Forbidden);

        }



        LogAuditAction(id, result.Value.Filename, "DOC_PREVIEW", $"Accessed document preview '{result.Value.Filename}'.");



        var ext = Path.GetExtension(result.Value.Filename)?.ToLowerInvariant();

        if (ext == ".tif" || ext == ".tiff" || result.Value.MimeType.Contains("tiff", StringComparison.OrdinalIgnoreCase))

        {

            try

            {

                using var ms = new MemoryStream();

                await result.Value.FileStream.CopyToAsync(ms, ct);

                var bytes = ms.ToArray();



                // Decode TIFF using OpenCV/System.Drawing in memory for preview

                using var mat = OpenCvSharp.Cv2.ImDecode(bytes, OpenCvSharp.ImreadModes.Color);

                if (!mat.Empty())

                {

                    var pngBytes = mat.ImEncode(".png");

                    return File(pngBytes, "image/png");

                }

            }

            catch (Exception ex)

            {

                _logger.LogWarning(ex, "Failed to render inline TIFF preview for document {DocumentId}, serving original stream.", id);

            }

        }



        Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline")

        {

            FileName = result.Value.Filename

        }.ToString();



        return File(result.Value.FileStream, result.Value.MimeType);

    }



    /// <summary>Upload a new document (multipart/form-data). Accepts PDF, DOCX, JPG, PNG, TIFF up to 2 GB.</summary>

    [HttpPost]
    [DisableRequestSizeLimit]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSizeBytes, ValueLengthLimit = int.MaxValue)]

    [RequestSizeLimit(MaxFileSizeBytes)]

    [ProducesResponseType(typeof(UploadDocumentResponseDto), StatusCodes.Status201Created)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]

    public async Task<IActionResult> UploadDocument(

        [FromForm] UploadDocumentRequestDto request, CancellationToken ct)

    {

        var (userId, zoneId, departmentId, roleId) = ExtractUserClaimsWithRole();



        // Enforce Rule 1 & Rule 19: Document creation is restricted ONLY to Agency Maker (7) and Super Admin (1)

        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin && roleId != (int)MC.DMS.Domain.Enums.UserRole.AgencyMaker)

        {

            _logger.LogWarning("Unauthorized document upload attempt by User {UserId} with RoleId {RoleId}", userId, roleId);

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Document creation is restricted to Agency Maker and Super Admin roles only.",

                statusCode: StatusCodes.Status403Forbidden);

        }





        if (request.File is null || request.File.Length == 0)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",

                title: "Validation Failed",

                detail: "A file is required for upload.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        var maxFileBytes = (long)_uploadOptions.MaxFileSizeMB * 1024 * 1024;

        if (request.File.Length > maxFileBytes)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/file-too-large",

                title: "File Too Large",

                detail: $"File size exceeds the maximum allowed size of {_uploadOptions.MaxFileSizeMB}MB. Received: {request.File.Length / (1024 * 1024)}MB.",

                statusCode: StatusCodes.Status413PayloadTooLarge);

        }



        var extension = Path.GetExtension(request.File.FileName);

        if (string.IsNullOrWhiteSpace(extension) || !AcceptedExtensions.Contains(extension))

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/invalid-file-type",

                title: "Invalid File Type",

                detail: $"File type '{extension}' is not accepted. Accepted formats: PDF, JPG, JPEG, TIFF.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        // Validate File Signature (Magic Bytes) and compute SHA-256 Hash

        await using var fileStream = request.File.OpenReadStream();

        var validationResult = await _fileSignatureValidator.ValidateAndHashAsync(

            fileStream, request.File.FileName, request.File.ContentType, ct);



        if (!validationResult.IsValid)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/invalid-file-signature",

                title: "File Signature Validation Failed",

                detail: validationResult.ErrorMessage,

                statusCode: StatusCodes.Status400BadRequest);

        }



        var effectiveDepartmentId = request.DepartmentId ?? departmentId ?? zoneId ?? userId;

        var effectiveZoneId = request.ZoneId ?? zoneId ?? 0;

        var titleToUse = !string.IsNullOrWhiteSpace(request.Title)

            ? request.Title

            : (!string.IsNullOrWhiteSpace(request.FileNumber) ? request.FileNumber : Path.GetFileNameWithoutExtension(request.File.FileName));



        // Authoritative Server-Side Page Count Detection:
        // Always inspect the actual file stream directly for PDF and multi-page TIFF formats.
        // The server does NOT blindly trust client-supplied fallback page counts.
        int detectedPages = 0;
        var fileExt = Path.GetExtension(request.File.FileName)?.ToLowerInvariant();
        if (fileExt is ".pdf" or ".tif" or ".tiff")
        {
            detectedPages = await DetectPageCountAsync(fileStream, request.File.FileName, ct);
        }

        if (detectedPages <= 0 && request.TotalPages.HasValue && request.TotalPages.Value > 0)
        {
            detectedPages = request.TotalPages.Value;
        }

        if (detectedPages <= 0)
        {
            detectedPages = 1;
        }



        var command = new MC.DMS.Application.Models.UploadDocumentCommand

        {

            Title = titleToUse,

            TitlePa = request.TitlePa,

            Filename = request.File.FileName,

            FileStream = fileStream,

            FileSizeBytes = request.File.Length,

            ContentType = validationResult.DetectedMimeType,

            CategoryId = request.CategoryId is > 0 ? request.CategoryId : null,

            DepartmentId = effectiveDepartmentId,

            ZoneId = effectiveZoneId,

            WardId = request.WardId,

            UploadedByUserId = userId,

            Description = request.Description,

            Tags = request.Tags?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),

            DoOcr = request.DoOcr,

            CorrectionSuggestion = request.CorrectionSuggestion,

            FileHash = validationResult.FileHash,

            FileNumber = request.FileNumber,

            TotalPages = detectedPages > 0 ? detectedPages : 1,

            ProcessedPages = detectedPages > 0 ? detectedPages : 1

        };



        _logger.LogInformation("Document upload initiated by user {UserId}: {Filename} (Hash: {Hash})", userId, request.File.FileName, validationResult.FileHash);



        var result = await _documentService.UploadDocumentAsync(command, ct);



        if (result.IsFailure)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/upload-failed",

                title: "Upload Failed",

                detail: result.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        var response = new UploadDocumentResponseDto(result.Value);

        LogAuditAction(result.Value, request.File?.FileName, "DOC_UPLOAD", $"Uploaded document file '{request.File?.FileName}' ({(request.File?.Length ?? 0) / 1024.0:F1} KB).");



        return CreatedAtAction(nameof(GetDocument), new { id = result.Value }, response);

    }



    /// <summary>

    /// Checks whether an active digital document already exists for a physical DocumentIndex ID.

    /// Used by Maker upload workspace to determine if upload should be new or replacement.

    /// </summary>

    [HttpGet("by-index/{docIndexId:int}")]

    [ProducesResponseType(typeof(ExistingIndexDocumentResponseDto), StatusCodes.Status200OK)]

    public async Task<IActionResult> GetDocumentByIndexId(int docIndexId, CancellationToken ct)

    {

        var (userId, zoneId, departmentId) = ExtractUserClaims();

        var result = await _documentService.GetDocumentByIndexIdAsync(docIndexId, userId, zoneId, departmentId, ct);



        if (result.IsFailure)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: result.Error,

                statusCode: StatusCodes.Status403Forbidden);

        }



        var doc = result.Value;

        if (doc is null)

        {

            return Ok(new ExistingIndexDocumentResponseDto(

                HasDocument: false,

                Document: null

            ));

        }



        var dto = new ExistingDocumentDetailsDto(

            Id: doc.Id,

            DocIndexId: doc.DocIndexId ?? docIndexId,

            FileNumber: doc.FileNumber ?? string.Empty,

            Title: doc.Title,

            Filename: doc.Filename,

            FileExtension: doc.FileExtension,

            FileSizeBytes: doc.FileSizeBytes,

            MimeType: doc.MimeType,

            Version: doc.Version,

            Status: doc.Status,

            DigitizationStatus: doc.DigitizationStatus ?? "Pending Metadata",

            TotalPages: doc.TotalPages ?? 1,

            UploadedAt: doc.CreatedAt,

            UpdatedAt: doc.UpdatedAt,

            PreviewUrl: $"/api/v1/documents/{doc.Id}/preview"

        );



        return Ok(new ExistingIndexDocumentResponseDto(

            HasDocument: true,

            Document: dto

        ));

    }



    /// <summary>

    /// Replaces the scanned physical document file for a DocumentIndex with a new version (Version N+1).

    /// Preserves Version N in history and retains all existing metadata.

    /// </summary>

    [HttpPost("by-index/{docIndexId:int}/replace")]
    [DisableRequestSizeLimit]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSizeBytes, ValueLengthLimit = int.MaxValue)]

    [RequestSizeLimit(MaxFileSizeBytes)]

    [ProducesResponseType(typeof(UploadDocumentResponseDto), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> ReplaceDocumentByIndexId(

        int docIndexId,

        [FromForm] UploadDocumentRequestDto request,

        [FromForm] string? changeNotes,

        CancellationToken ct)

    {

        var (userId, zoneId, departmentId, roleId) = ExtractUserClaimsWithRole();



        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin && roleId != (int)MC.DMS.Domain.Enums.UserRole.AgencyMaker)

        {

            _logger.LogWarning("Unauthorized document replacement attempt by User {UserId} with RoleId {RoleId}", userId, roleId);

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Document replacement is restricted to Agency Maker and Super Admin roles only.",

                statusCode: StatusCodes.Status403Forbidden);

        }



        if (request.File is null || request.File.Length == 0)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",

                title: "Validation Failed",

                detail: "A replacement file is required.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        var maxFileBytes = (long)_uploadOptions.MaxFileSizeMB * 1024 * 1024;

        if (request.File.Length > maxFileBytes)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/file-too-large",

                title: "File Too Large",

                detail: $"File size exceeds the maximum allowed size of {_uploadOptions.MaxFileSizeMB}MB.",

                statusCode: StatusCodes.Status413PayloadTooLarge);

        }



        var extension = Path.GetExtension(request.File.FileName);

        if (string.IsNullOrWhiteSpace(extension) || !AcceptedExtensions.Contains(extension))

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/invalid-file-type",

                title: "Invalid File Type",

                detail: $"File type '{extension}' is not accepted. Accepted formats: PDF, JPG, JPEG, TIFF.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        await using var fileStream = request.File.OpenReadStream();

        var validationResult = await _fileSignatureValidator.ValidateAndHashAsync(

            fileStream, request.File.FileName, request.File.ContentType, ct);



        if (!validationResult.IsValid)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/invalid-file-signature",

                title: "File Signature Validation Failed",

                detail: validationResult.ErrorMessage,

                statusCode: StatusCodes.Status400BadRequest);

        }



        // Authoritative Server-Side Page Count Detection:
        // Always inspect the actual file stream directly for PDF and multi-page TIFF formats.
        // The server does NOT blindly trust client-supplied fallback page counts.
        int detectedPages = 0;
        var fileExt = Path.GetExtension(request.File.FileName)?.ToLowerInvariant();
        if (fileExt is ".pdf" or ".tif" or ".tiff")
        {
            detectedPages = await DetectPageCountAsync(fileStream, request.File.FileName, ct);
        }

        if (detectedPages <= 0 && request.TotalPages.HasValue && request.TotalPages.Value > 0)
        {
            detectedPages = request.TotalPages.Value;
        }

        if (detectedPages <= 0)
        {
            detectedPages = 1;
        }



        var command = new MC.DMS.Application.Models.UploadDocumentCommand

        {

            Title = request.Title ?? string.Empty,

            TitlePa = request.TitlePa,

            Filename = request.File.FileName,

            FileStream = fileStream,

            FileSizeBytes = request.File.Length,

            ContentType = validationResult.DetectedMimeType,

            CategoryId = request.CategoryId is > 0 ? request.CategoryId : null,

            DepartmentId = request.DepartmentId ?? departmentId ?? 0,

            ZoneId = request.ZoneId ?? zoneId ?? 0,

            WardId = request.WardId,

            UploadedByUserId = userId,

            Description = request.Description,

            Tags = request.Tags?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),

            DoOcr = request.DoOcr,

            CorrectionSuggestion = request.CorrectionSuggestion,

            FileHash = validationResult.FileHash,

            FileNumber = request.FileNumber,

            TotalPages = detectedPages > 0 ? detectedPages : 1,

            ProcessedPages = detectedPages > 0 ? detectedPages : 1

        };



        var result = await _documentService.ReplaceDocumentAsync(docIndexId, command, changeNotes, ct);



        if (result.IsFailure)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/replacement-failed",

                title: "Replacement Failed",

                detail: result.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        return Ok(new UploadDocumentResponseDto(result.Value));

    }



    /// <summary>

    /// Multi-file batch upload (multipart/form-data).

    /// Accepts multiple PDF, JPG, JPEG, TIFF files with per-file validation & failure isolation.

    /// </summary>

    [HttpPost("bulk")]
    [DisableRequestSizeLimit]
    [RequestFormLimits(MultipartBodyLengthLimit = 4096L * 1024 * 1024, ValueLengthLimit = int.MaxValue)]

    [RequestSizeLimit(4096L * 1024 * 1024)] // 4 GB (Batch upload)

    [ProducesResponseType(typeof(MC.DMS.Application.Models.BulkUploadResponseDto), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> UploadBulkDocuments(

        [FromForm] BulkUploadRequestDto request, CancellationToken ct)

    {

        var (userId, zoneId, departmentId, roleId) = ExtractUserClaimsWithRole();



        // Enforce Rule 1 & Rule 19: Document creation is restricted ONLY to Agency Maker (7) and Super Admin (1)

        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin && roleId != (int)MC.DMS.Domain.Enums.UserRole.AgencyMaker)

        {

            _logger.LogWarning("Unauthorized bulk document upload attempt by User {UserId} with RoleId {RoleId}", userId, roleId);

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Document creation is restricted to Agency Maker and Super Admin roles only.",

                statusCode: StatusCodes.Status403Forbidden);

        }





        if (request.Files is null || request.Files.Count == 0)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",

                title: "Validation Failed",

                detail: "At least one file is required for bulk upload.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        if (request.Files.Count > _uploadOptions.MaxFilesPerBatch)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/too-many-files",

                title: "Too Many Files",

                detail: $"Maximum allowed files per batch is {_uploadOptions.MaxFilesPerBatch}. Received: {request.Files.Count}.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        long totalBatchSize = request.Files.Sum(f => f.Length);

        long maxBatchBytes = (long)_uploadOptions.MaxBatchSizeMB * 1024 * 1024;

        if (totalBatchSize > maxBatchBytes)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/batch-too-large",

                title: "Batch Size Exceeded",

                detail: $"Total batch size exceeds maximum allowed of {_uploadOptions.MaxBatchSizeMB}MB. Received: {totalBatchSize / (1024 * 1024)}MB.",

                statusCode: StatusCodes.Status413PayloadTooLarge);

        }



        var commands = new List<MC.DMS.Application.Models.UploadDocumentCommand>();

        var validationFailures = new List<MC.DMS.Application.Models.FileUploadStatusDto>();

        long maxFileBytes = (long)_uploadOptions.MaxFileSizeMB * 1024 * 1024;

        var effectiveDepartmentId = request.DepartmentId ?? departmentId ?? zoneId ?? userId;

        var effectiveZoneId = request.ZoneId ?? zoneId ?? 0;



        foreach (var file in request.Files)

        {

            if (file is null || file.Length == 0)

            {

                validationFailures.Add(new MC.DMS.Application.Models.FileUploadStatusDto(

                    file?.FileName ?? "Unknown", null, "Rejected", false, "Empty file.", null));

                continue;

            }



            if (file.Length > maxFileBytes)

            {

                validationFailures.Add(new MC.DMS.Application.Models.FileUploadStatusDto(

                    file.FileName, null, "Rejected", false, $"File exceeds max size of {_uploadOptions.MaxFileSizeMB}MB.", null));

                continue;

            }



            var extension = Path.GetExtension(file.FileName);

            if (string.IsNullOrWhiteSpace(extension) || !AcceptedExtensions.Contains(extension))

            {

                validationFailures.Add(new MC.DMS.Application.Models.FileUploadStatusDto(

                    file.FileName, null, "Rejected", false, $"Extension '{extension}' is not allowed. Only PDF, JPG, JPEG, TIFF are accepted.", null));

                continue;

            }



            // Inspect Magic Bytes

            var stream = file.OpenReadStream();

            var valResult = await _fileSignatureValidator.ValidateAndHashAsync(stream, file.FileName, file.ContentType, ct);

            if (!valResult.IsValid)

            {

                validationFailures.Add(new MC.DMS.Application.Models.FileUploadStatusDto(

                    file.FileName, null, "Rejected", false, valResult.ErrorMessage, null));

                continue;

            }



            var fileTitle = !string.IsNullOrWhiteSpace(request.Title)

                ? $"{request.Title} - {Path.GetFileNameWithoutExtension(file.FileName)}"

                : Path.GetFileNameWithoutExtension(file.FileName);



            int filePages = await DetectPageCountAsync(stream, file.FileName, ct);



            commands.Add(new MC.DMS.Application.Models.UploadDocumentCommand

            {

                Title = fileTitle,

                TitlePa = request.TitlePa,

                Filename = file.FileName,

                FileStream = stream,

                FileSizeBytes = file.Length,

                ContentType = valResult.DetectedMimeType,

                CategoryId = request.CategoryId is > 0 ? request.CategoryId : null,

                DepartmentId = effectiveDepartmentId,

                ZoneId = effectiveZoneId,

                WardId = request.WardId,

                UploadedByUserId = userId,

                Description = request.Description,

                Tags = request.Tags?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),

                DoOcr = request.DoOcr,

                FileHash = valResult.FileHash,

                TotalPages = filePages,

                ProcessedPages = filePages

            });

        }



        var bulkResult = await _documentService.BulkUploadDocumentsAsync(commands, ct);

        if (bulkResult.IsFailure)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/bulk-upload-failed",

                title: "Bulk Upload Failed",

                detail: bulkResult.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        // Merge validation failures into response

        if (validationFailures.Count > 0)

        {

            var combinedFiles = new List<MC.DMS.Application.Models.FileUploadStatusDto>(bulkResult.Value.Files);

            combinedFiles.AddRange(validationFailures);



            var finalResponse = new MC.DMS.Application.Models.BulkUploadResponseDto(

                BatchId: bulkResult.Value.BatchId,

                TotalSubmitted: request.Files.Count,

                SuccessCount: bulkResult.Value.SuccessCount,

                FailedCount: bulkResult.Value.FailedCount + validationFailures.Count,

                Files: combinedFiles);



            return Ok(finalResponse);

        }



        return Ok(bulkResult.Value);

    }



    /// <summary>

    /// Preview OCR text extraction and AI classification before uploading/persisting document.

    /// Runs Step 3 (Multilingual OCR) and Step 4 (Gemini AI) on demand without saving to DB.

    /// </summary>

    [HttpPost("ocr-preview")]

    [RequestSizeLimit(MaxFileSizeBytes)]

    [ProducesResponseType(typeof(OcrPreviewResponseDto), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> PreviewOcr(

        IFormFile file,

        [FromServices] IOcrProcessingService ocrProcessingService,

        [FromServices] IDocumentClassifier classifier,

        CancellationToken ct)

    {

        if (file is null || file.Length == 0)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",

                title: "Validation Failed",

                detail: "A file is required for OCR preview.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        using var ms = new MemoryStream();

        await file.OpenReadStream().CopyToAsync(ms, ct);

        var imageBytes = ms.ToArray();

        ms.Position = 0;



        // 1. Run Step 3 OCR

        var ocrResult = await ocrProcessingService.PerformOcrAsync(

            documentId: 0, ms, languageHint: "mixed", ct);



        string? aiCategory = ocrResult.DocumentClassification?.Category;

        double aiConfidence = Convert.ToDouble(ocrResult.DocumentClassification?.Confidence ?? 0m);

        IReadOnlyList<string> keywords = Array.Empty<string>();

        string summary = string.Empty;



        // 2. Run Step 4 Gemini AI Classification if OCR text is present

        if (classifier is not null && !string.IsNullOrWhiteSpace(ocrResult.ExtractedText))

        {

            try

            {

                var classification = await classifier.ClassifyAsync(

                    ocrResult.ExtractedText, imageBytes, file.FileName, ct);

                aiCategory = classification.Category;

                aiConfidence = Convert.ToDouble(classification.Confidence);

                keywords = classification.Keywords;

                summary = classification.Summary;

            }

            catch (Exception ex)

            {

                _logger.LogWarning(ex, "AI classification failed during OCR preview");

            }

        }



        var response = new OcrPreviewResponseDto(

            ExtractedText: ocrResult.ExtractedText,

            OcrLanguage: ocrResult.DetectedLanguage,

            OcrConfidence: Convert.ToDouble(ocrResult.OverallConfidence),

            AiCategory: aiCategory ?? "Unknown",

            AiConfidence: aiConfidence,

            IsHandwritten: ocrResult.IsHandwritten,

            SuggestedTags: keywords,

            Summary: summary);



        return Ok(response);

    }



    /// <summary>Update document metadata (title, category, description, tags).</summary>

    [HttpPut("{id:int}")]

    [ProducesResponseType(StatusCodes.Status204NoContent)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    public async Task<IActionResult> UpdateDocument(int id, [FromBody] UpdateDocumentRequestDto request, CancellationToken ct)

    {

        var (userId, _, _) = ExtractUserClaims();



        var tags = request.Tags?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);



        var result = await _documentService.UpdateDocumentAsync(

            id, request.Title, request.TitlePa, request.Description, request.CategoryId is > 0 ? request.CategoryId : null, tags, userId, ct);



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

                type: "https://mc-ludhiana-dms.gov.in/errors/update-failed",

                title: "Update Failed",

                detail: result.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        LogAuditAction(id, null, "DOC_METADATA_UPDATE", $"Updated metadata for document ID {id}. Title: '{request.Title}'.", newValues: request);

        return NoContent();

    }



    /// <summary>Gets saved sub-category, sector number, and file type classification for a document.</summary>
    [HttpGet("{id:int}/classification")]
    [ProducesResponseType(typeof(DocumentClassificationRecord), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDocumentClassification(int id, CancellationToken ct)
    {
        var record = await _metadataRepository.GetClassificationAsync(id, ct);
        return Ok(record ?? new DocumentClassificationRecord(id, null, null, null, null));
    }

    /// <summary>Saves sub-category, sector number, and file type classification for a document.</summary>
    [HttpPut("{id:int}/classification")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SaveDocumentClassification(
        int id,
        [FromBody] SaveDocumentClassificationRequestDto request,
        CancellationToken ct)
    {
        var (userId, _, _, _) = ExtractUserClaimsWithRole();
        await _metadataRepository.SaveClassificationAsync(
            id,
            request.SubCategoryId is > 0 ? request.SubCategoryId : null,
            request.SectorNo,
            request.DocumentFileType,
            userId,
            ct);

        return Ok(new { Message = "Document classification saved successfully." });
    }

    /// <summary>Gets the dynamic metadata field definitions and existing values for a document.</summary>

    [HttpGet("{id:int}/metadata-definition")]

    [ProducesResponseType(typeof(IReadOnlyList<DocumentMetadataFieldRecord>), StatusCodes.Status200OK)]

    public async Task<IActionResult> GetMetadataDefinition(int id, [FromQuery] int? categoryId, CancellationToken ct)

    {

        var fields = await _metadataRepository.GetDefinitionAsync(id, categoryId, ct);

        return Ok(fields);

    }



    /// <summary>Saves dynamic metadata field values for a document.</summary>

    [HttpPost("{id:int}/metadata")]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> SaveMetadata(int id, [FromBody] List<DocumentMetadataValueDto> values, CancellationToken ct)

    {

        var (userId, _, _, roleId) = ExtractUserClaimsWithRole();



        // Enforce maker ownership check

        if (roleId == (int)UserRole.AgencyMaker || roleId == (int)UserRole.DepartmentMaker)

        {

            var doc = await _documentService.GetDocumentByIdAsync(id, userId, null, null, ct);

            if (doc.IsSuccess && doc.Value.UploadedBy != userId)

            {

                return Problem(

                    type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                    title: "Access Denied",

                    detail: "You can only edit metadata for documents uploaded by you.",

                    statusCode: StatusCodes.Status403Forbidden);

            }

        }



        await _metadataRepository.SaveValuesAsync(id, userId, values, ct);

        return Ok(new { Message = "Metadata saved successfully." });

    }



    /// <summary>Submits an uploaded document with completed metadata to the Agency Checker QC queue.</summary>

    [HttpPost("{id:int}/submit-qc")]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> SubmitToQc(int id, [FromBody] SubmitQcRequestDto? request, CancellationToken ct)

    {

        var (userId, _, _, roleId) = ExtractUserClaimsWithRole();



        if (roleId != (int)UserRole.SuperAdmin && roleId != (int)UserRole.AgencyMaker && roleId != (int)UserRole.DepartmentMaker)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Only Makers or Super Admin can submit documents to QC.",

                statusCode: StatusCodes.Status403Forbidden);

        }



        if (roleId == (int)UserRole.AgencyMaker || roleId == (int)UserRole.DepartmentMaker)

        {

            var doc = await _documentService.GetDocumentByIdAsync(id, userId, null, null, ct);

            if (doc.IsSuccess && doc.Value.UploadedBy != userId)

            {

                return Problem(

                    type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                    title: "Access Denied",

                    detail: "You can only submit documents uploaded by you to QC.",

                    statusCode: StatusCodes.Status403Forbidden);

            }

        }



        try

        {

            await _metadataRepository.SubmitToQcAsync(id, userId, request?.Remarks, ct);

            return Ok(new { Message = "Document submitted to Agency Checker successfully." });

        }

        catch (Exception ex)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/submit-failed",

                title: "Submit Failed",

                detail: ex.Message,

                statusCode: StatusCodes.Status400BadRequest);

        }

    }



    /// <summary>Soft-delete a document (move to trash).</summary>

    [HttpDelete("{id:int}")]

    [ProducesResponseType(StatusCodes.Status204NoContent)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    public async Task<IActionResult> DeleteDocument(int id, CancellationToken ct)

    {

        var (userId, _, _) = ExtractUserClaims();



        _logger.LogInformation("Soft delete requested by user {UserId} for document {DocumentId}", userId, id);



        var result = await _documentService.DeleteDocumentAsync(id, userId, ct);



        if (result.IsFailure)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/delete-failed",

                title: "Delete Failed",

                detail: result.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        LogAuditAction(id, null, "DOC_DELETE", $"Moved document ID {id} to trash (soft-delete).");

        return NoContent();

    }



    /// <summary>Restore a soft-deleted document from trash.</summary>

    [HttpPost("{id:int}/restore")]

    [ProducesResponseType(StatusCodes.Status204NoContent)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    public async Task<IActionResult> RestoreDocument(int id, CancellationToken ct)

    {

        var (userId, _, _) = ExtractUserClaims();



        _logger.LogInformation("Restore from trash requested by user {UserId} for document {DocumentId}", userId, id);



        var result = await _documentService.RestoreDocumentAsync(id, ct);



        if (result.IsFailure)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/restore-failed",

                title: "Restore Failed",

                detail: result.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        LogAuditAction(id, null, "DOC_RESTORE", $"Restored document ID {id} from trash.");

        return NoContent();

    }



    /// <summary>Permanently delete a document. Requires OTP verification.</summary>

    [HttpDelete("{id:int}/permanent")]

    [ProducesResponseType(StatusCodes.Status204NoContent)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> PermanentDelete(

        int id, [FromBody] PermanentDeleteRequestDto request, CancellationToken ct)

    {

        var (userId, _, _) = ExtractUserClaims();



        _logger.LogWarning("Permanent delete requested by user {UserId} for document {DocumentId}", userId, id);



        var result = await _documentService.PermanentDeleteAsync(id, userId, request.OtpCode, ct);



        if (result.IsFailure)

        {

            if (result.Error!.Contains("OTP", StringComparison.OrdinalIgnoreCase)

                || result.Error.Contains("verification", StringComparison.OrdinalIgnoreCase))

            {

                return Problem(

                    type: "https://mc-ludhiana-dms.gov.in/errors/otp-verification-failed",

                    title: "OTP Verification Failed",

                    detail: result.Error,

                    statusCode: StatusCodes.Status403Forbidden);

            }



            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/permanent-delete-failed",

                title: "Permanent Delete Failed",

                detail: result.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        LogAuditAction(id, null, "DOC_PERMANENT_DELETE", $"Permanently purged document ID {id} with OTP verification.");

        return NoContent();

    }



    /// <summary>Create a share link for a document with optional redaction and passcode protection.</summary>

    [HttpPost("{id:int}/share")]

    [ProducesResponseType(typeof(ShareDocumentResponseDto), StatusCodes.Status201Created)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    public async Task<IActionResult> ShareDocument(

        int id, [FromBody] ShareDocumentRequestDto request, CancellationToken ct)

    {

        var (userId, _, _) = ExtractUserClaims();



        _logger.LogInformation("Share link creation requested by user {UserId} for document {DocumentId}", userId, id);



        var result = await _documentService.ShareDocumentAsync(

            id,

            userId,

            request.IsRedacted,

            request.Passcode,

            request.ExpirationDays ?? 7,

            request.MaxViews,

            request.TargetAudienceType ?? "ANYONE_WITH_PASSCODE",

            request.AllowedUserIds,

            request.AllowedRoleIds,

            request.RecipientPhone,

            request.RecipientEmail,

            request.RequireAuth ?? true,

            request.RequireOtp ?? false,

            request.AllowDownload ?? false,

            request.AllowPrint ?? false,

            ct);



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

                type: "https://mc-ludhiana-dms.gov.in/errors/share-failed",

                title: "Share Failed",

                detail: result.Error,

                statusCode: StatusCodes.Status400BadRequest);

        }



        var response = new ShareDocumentResponseDto(

            result.Value.ShareLinkId, result.Value.AccessToken, result.Value.ExpiresAt);



        LogAuditAction(id, null, "DOC_SHARE", $"Created share link. Audience: {request.TargetAudienceType ?? "ANYONE"}, AllowDownload: {request.AllowDownload ?? false}, Expiration: {request.ExpirationDays ?? 7} days.");

        return Created($"/api/v1/shared/{result.Value.AccessToken}", response);

    }



    /// <summary>Get a paged list of soft-deleted (trashed) documents.</summary>

    [HttpGet("trash")]

    [ProducesResponseType(typeof(PagedResult<TrashDocumentRecord>), StatusCodes.Status200OK)]

    public async Task<IActionResult> GetTrash(

        [FromQuery] int page = 1,

        [FromQuery] int pageSize = 20,

        CancellationToken ct = default)

    {

        var (userId, zoneId, departmentId) = ExtractUserClaims();



        var result = await _documentService.GetTrashAsync(

            new PaginationParams(page, pageSize), userId, zoneId, departmentId, ct);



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





    /// <summary>Get version history for a specific document.</summary>

    [HttpGet("{id:int}/versions")]

    [ProducesResponseType(typeof(IReadOnlyList<DocumentVersionRecord>), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> GetVersions(int id, CancellationToken ct)

    {

        var (userId, zoneId, departmentId) = ExtractUserClaims();



        var result = await _documentService.GetDocumentVersionsAsync(id, userId, zoneId, departmentId, ct);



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

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: result.Error,

                statusCode: StatusCodes.Status403Forbidden);

        }



        return Ok(result.Value);

    }





    // ─── Agency Checker Endpoints ─────────────────────────────────────────────



    /// <summary>

    /// Get paged shared available queue of unclaimed documents pending Agency Checker review (iAssignedCheckerId IS NULL).

    /// </summary>

    [HttpGet("agency-checker/available")]

    [ProducesResponseType(typeof(PagedResult<AgencyCheckerItemRecord>), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> GetAgencyCheckerAvailableQueue(

        [FromQuery] int page = 1,

        [FromQuery] int pageSize = 20,

        [FromQuery] int? departmentId = null,

        [FromQuery] string? search = null,

        [FromServices] IDocumentRepository documentRepository = null!,

        CancellationToken ct = default)

    {

        var (userId, _, _, roleId) = ExtractUserClaimsWithRole();



        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.AgencyChecker && roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Only Agency Checkers and Super Admin can access the Agency Checker Queue.",

                statusCode: StatusCodes.Status403Forbidden);

        }



        page = Math.Max(1, page);

        pageSize = Math.Clamp(pageSize, 1, 100);



        var result = await documentRepository.GetAgencyCheckerAvailableQueuePagedAsync(

            new PaginationParams(page, pageSize), departmentId, search, ct);



        return Ok(result);

    }



    /// <summary>

    /// Get paged personal bucket of documents claimed by the logged-in Agency Checker (iAssignedCheckerId = currentUserId).

    /// </summary>

    [HttpGet("agency-checker/my-bucket")]

    [ProducesResponseType(typeof(PagedResult<AgencyCheckerItemRecord>), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> GetAgencyCheckerMyBucket(

        [FromQuery] int page = 1,

        [FromQuery] int pageSize = 20,

        [FromQuery] string? search = null,

        [FromServices] IDocumentRepository documentRepository = null!,

        CancellationToken ct = default)

    {

        var (userId, _, _, roleId) = ExtractUserClaimsWithRole();



        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.AgencyChecker && roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Only Agency Checkers and Super Admin can access the Agency Checker Bucket.",

                statusCode: StatusCodes.Status403Forbidden);

        }



        page = Math.Max(1, page);

        pageSize = Math.Clamp(pageSize, 1, 100);



        var result = await documentRepository.GetAgencyCheckerMyBucketPagedAsync(

            userId, new PaginationParams(page, pageSize), search, ct);



        return Ok(result);

    }



    /// <summary>

    /// Atomically claim/pick a document from the shared queue into the authenticated Agency Checker's personal bucket.

    /// Uses optimistic concurrency control via SQL @@ROWCOUNT.

    /// </summary>

    [HttpPost("{id:int}/claim")]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> ClaimDocument(

        int id,

        [FromServices] IDocumentRepository documentRepository = null!,

        CancellationToken ct = default)

    {

        var (userId, _, _, roleId) = ExtractUserClaimsWithRole();



        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.AgencyChecker && roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Only Agency Checkers can pick/claim documents.",

                statusCode: StatusCodes.Status403Forbidden);

        }



        var isClaimed = await documentRepository.ClaimDocumentForAgencyCheckerAsync(id, userId, ct);



        if (!isClaimed)

        {

            _logger.LogWarning("Document {DocId} claim failed — already claimed or not pending for user {UserId}", id, userId);



            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/already-claimed",

                title: "Document Already Claimed",

                detail: "This document has already been claimed by another checker.",

                statusCode: StatusCodes.Status409Conflict);

        }



        _logger.LogInformation("Document {DocId} successfully claimed by Agency Checker {UserId}", id, userId);



        return Ok(new { success = true, message = "Document claimed successfully" });

    }



    /// <summary>

    /// Approve, reject, or remark on a claimed document in Agency Checker bucket.

    /// </summary>

    [HttpPost("{id:int}/agency-review")]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> ReviewDocumentByAgencyChecker(

        int id,

        [FromBody] AgencyCheckerReviewRequestDto request,

        [FromServices] IDocumentRepository documentRepository = null!,

        CancellationToken ct = default)

    {

        var (userId, _, _, roleId) = ExtractUserClaimsWithRole();



        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.AgencyChecker && roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Only Agency Checkers can review documents.",

                statusCode: StatusCodes.Status403Forbidden);

        }



        var isRejectOrRevert = string.Equals(request.Decision, "reject", StringComparison.OrdinalIgnoreCase) ||

                               string.Equals(request.Decision, "revert", StringComparison.OrdinalIgnoreCase);



        if (isRejectOrRevert && string.IsNullOrWhiteSpace(request.Remarks))

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",

                title: "Validation Failed",

                detail: "Reversion remarks are mandatory when reverting a document.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        try

        {

            // Map 'revert' to 'reject' for the database stored procedure while preserving client terminology

            var normalizedDecision = isRejectOrRevert ? "reject" : request.Decision.ToLower();

            await documentRepository.ReviewDocumentByAgencyCheckerAsync(

                id, userId, normalizedDecision,

                request.IsLegible, request.IsPageCountMatched, request.IsMarginAligned, request.IsComplete,

                request.RejectionCategory, request.Remarks, ct);



            var displayDecision = isRejectOrRevert ? "Reverted" : "Approved";

            return Ok(new { success = true, message = $"Document successfully marked as {displayDecision}." });

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Error processing Agency Checker review for document {DocId}", id);

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/review-failed",

                title: "Review Failed",

                detail: ex.Message,

                statusCode: StatusCodes.Status400BadRequest);

        }

    }



    /// <summary>

    /// Get summary dashboard metrics for Agency Checker.

    /// </summary>

    [HttpGet("agency-checker/metrics")]

    [ProducesResponseType(typeof(AgencyCheckerMetricsRecord), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]

    public async Task<IActionResult> GetAgencyCheckerMetrics(

        [FromQuery] DateTime? fromDate = null,

        [FromQuery] DateTime? toDate = null,

        [FromServices] IDocumentRepository documentRepository = null!,

        CancellationToken ct = default)

    {

        var (userId, _, _, roleId) = ExtractUserClaimsWithRole();



        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.AgencyChecker && roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/access-denied",

                title: "Access Denied",

                detail: "Only Agency Checkers and Super Admin can view Agency Checker metrics.",

                statusCode: StatusCodes.Status403Forbidden);

        }



        var metrics = await documentRepository.GetAgencyCheckerMetricsAsync(userId, fromDate, toDate, ct);

        return Ok(metrics);

    }



    /// <summary>

    /// Get summary dashboard metrics for Agency Maker / Operator.

    /// </summary>

    [HttpGet("agency-maker/metrics")]

    [ProducesResponseType(typeof(MakerMetricsRecord), StatusCodes.Status200OK)]

    public async Task<IActionResult> GetMakerMetrics(

        [FromQuery] DateTime? fromDate = null,

        [FromQuery] DateTime? toDate = null,

        [FromServices] IDocumentRepository documentRepository = null!,

        CancellationToken ct = default)

    {

        var (userId, _, _, _) = ExtractUserClaimsWithRole();

        var metrics = await documentRepository.GetMakerMetricsAsync(userId, fromDate, toDate, ct);

        return Ok(metrics);

    }



    // ─── Department Admin Endpoints ──────────────────────────────────────────



    /// <summary>
    /// Get paged list of documents pending Department Admin allocation / review (supports unmapped block filter).
    /// </summary>
    [HttpGet("dept-admin/queue")]
    [ProducesResponseType(typeof(PagedResult<AgencyCheckerItemRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeptAdminQueue(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? zoneId = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] int? wardId = null,
        [FromQuery] bool onlyUnmappedBlock = false,
        [FromQuery] string? search = null,
        [FromServices] IDocumentRepository documentRepository = null!,
        CancellationToken ct = default)
    {
        var (adminUserId, _, _, roleId) = ExtractUserClaimsWithRole();
        var effectiveZoneId = ResolveAdminEffectiveZoneId(roleId, zoneId);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var result = await documentRepository.GetDeptAdminPendingQueuePagedAsync(
            new PaginationParams(page, pageSize), departmentId, search, effectiveZoneId, categoryId, wardId, onlyUnmappedBlock, adminUserId, ct);

        return Ok(result);
    }



    /// <summary>
    /// Get list of active Department Checkers (zone-scoped for Zone Admin) with block counts.
    /// </summary>
    [HttpGet("dept-admin/checkers")]
    [ProducesResponseType(typeof(IReadOnlyList<DepartmentCheckerRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDepartmentCheckers(
        [FromQuery] int? departmentId = null,
        [FromQuery] int? zoneId = null,
        [FromServices] IDocumentRepository documentRepository = null!,
        CancellationToken ct = default)
    {
        var (adminUserId, _, _, roleId) = ExtractUserClaimsWithRole();
        var effectiveZoneId = ResolveAdminEffectiveZoneId(roleId, zoneId);
        var checkers = await documentRepository.GetDepartmentCheckersAsync(departmentId, effectiveZoneId, adminUserId, ct);
        return Ok(checkers);
    }

    /// <summary>
    /// Get all unique Blocks in the Zone Admin's zone along with their currently assigned unique Checker and pending document count.
    /// </summary>
    [HttpGet("dept-admin/zone-blocks")]
    [ProducesResponseType(typeof(IReadOnlyList<ZoneBlockAssignmentRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeptAdminZoneBlocks(
        [FromQuery] int? zoneId = null,
        [FromServices] IDocumentRepository documentRepository = null!,
        CancellationToken ct = default)
    {
        var (adminUserId, _, _, roleId) = ExtractUserClaimsWithRole();
        var effectiveZoneId = ResolveAdminEffectiveZoneId(roleId, zoneId);
        var blocks = await documentRepository.GetZoneBlocksWithAssignmentsAsync(effectiveZoneId, adminUserId, ct);
        return Ok(blocks);
    }

    /// <summary>
    /// Assign one or more unique Blocks to a Department Checker (auto-routes documents in those Blocks to the Checker).
    /// </summary>
    [HttpPost("dept-admin/assign-blocks")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AssignBlocksToChecker(
        [FromBody] AssignBlocksToCheckerRequestDto request,
        [FromServices] IDocumentRepository documentRepository = null!,
        CancellationToken ct = default)
    {
        var (adminUserId, _, _, roleId) = ExtractUserClaimsWithRole();
        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin &&
            roleId != (int)MC.DMS.Domain.Enums.UserRole.DepartmentAdmin)
        {
            return Forbid();
        }

        if (request.CheckerUserId <= 0)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "Please select a valid Department Checker.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var effectiveZoneId = ResolveAdminEffectiveZoneId(roleId, request.ZoneId);

        try
        {
            var assignedCount = await documentRepository.AssignBlocksToCheckerAsync(
                request.CheckerUserId,
                request.WardIds ?? new List<int>(),
                adminUserId,
                effectiveZoneId,
                request.ReplaceCheckerBlocks,
                ct);

            return Ok(new
            {
                success = true,
                assignedCount,
                message = "Block assignment updated successfully."
            });
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/assignment-failed",
                title: "Block Assignment Failed",
                detail: ex.Message,
                statusCode: StatusCodes.Status400BadRequest);
        }
    }

    /// <summary>
    /// Unassign a Block from its current Department Checker.
    /// </summary>
    [HttpDelete("dept-admin/blocks/{wardId:int}/assignment")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UnassignBlock(
        int wardId,
        [FromQuery] int? zoneId = null,
        [FromServices] IDocumentRepository documentRepository = null!,
        CancellationToken ct = default)
    {
        var (adminUserId, _, _, roleId) = ExtractUserClaimsWithRole();
        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin &&
            roleId != (int)MC.DMS.Domain.Enums.UserRole.DepartmentAdmin)
        {
            return Forbid();
        }

        var effectiveZoneId = ResolveAdminEffectiveZoneId(roleId, zoneId);
        var success = await documentRepository.UnassignBlockAsync(wardId, adminUserId, effectiveZoneId, ct);
        return Ok(new { success, message = success ? "Block unassigned." : "Block had no active assignment." });
    }

    /// <summary>
    /// Backfill Zone and Block on a document whose Block was missing so it automatically routes to the Block's Checker.
    /// </summary>
    [HttpPost("{id:int}/backfill-block")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> BackfillDocumentBlock(
        int id,
        [FromBody] BackfillDocumentBlockRequestDto request,
        [FromServices] IDocumentRepository documentRepository = null!,
        CancellationToken ct = default)
    {
        var (adminUserId, _, _, roleId) = ExtractUserClaimsWithRole();
        if (roleId != (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin &&
            roleId != (int)MC.DMS.Domain.Enums.UserRole.DepartmentAdmin)
        {
            return Forbid();
        }

        if (request.ZoneId <= 0 || request.WardId <= 0)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "Both Zone and Block are required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var adminZoneId = ResolveAdminEffectiveZoneId(roleId, null);
        try
        {
            var success = await documentRepository.BackfillDocumentBlockAsync(
                id, request.ZoneId, request.WardId, adminUserId, adminZoneId, ct);

            return Ok(new { success, message = "Document Zone and Block updated. It will now appear in the assigned Checker's queue." });
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Backfill Failed",
                detail: ex.Message,
                statusCode: StatusCodes.Status400BadRequest);
        }
    }



    /// <summary>

    /// Assign a document to a Department Checker for Level-2 QC review.

    /// </summary>

    [HttpPost("{id:int}/assign-dept-checker")]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> AssignDeptChecker(

        int id,

        [FromBody] AssignDeptCheckerRequestDto request,

        [FromServices] IDocumentRepository documentRepository = null!,

        CancellationToken ct = default)

    {

        var (adminUserId, _, _, _) = ExtractUserClaimsWithRole();



        if (request.DeptCheckerUserId <= 0)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",

                title: "Validation Failed",

                detail: "Please select a valid Department Checker.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        var success = await documentRepository.AssignDeptCheckerAsync(

            id, request.DeptCheckerUserId, adminUserId, request.Remarks, ct);



        if (!success)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/assignment-failed",

                title: "Assignment Failed",

                detail: "Could not assign the document to the selected Department Checker.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        return Ok(new { success = true, message = "Document successfully assigned to Department Checker." });

    }



    /// <summary>
    /// Get paged queue of documents automatically routed to the authenticated Department Checker via their assigned Blocks, filterable by Department, Category, and Block.
    /// </summary>
    [HttpGet("dept-checker/queue")]
    [ProducesResponseType(typeof(PagedResult<AgencyCheckerItemRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeptCheckerQueue(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] int? wardId = null,
        [FromQuery] string? search = null,
        [FromServices] IDocumentRepository documentRepository = null!,
        CancellationToken ct = default)
    {
        var (checkerUserId, _, _, _) = ExtractUserClaimsWithRole();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var result = await documentRepository.GetDeptCheckerMyQueuePagedAsync(
            checkerUserId, new PaginationParams(page, pageSize), search, departmentId, categoryId, wardId, ct);

        return Ok(result);
    }

    /// <summary>
    /// Get Blocks currently assigned to the authenticated Department Checker.
    /// </summary>
    [HttpGet("dept-checker/my-blocks")]
    [ProducesResponseType(typeof(IReadOnlyList<CheckerAssignedBlockRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeptCheckerMyBlocks(
        [FromServices] IDocumentRepository documentRepository = null!,
        CancellationToken ct = default)
    {
        var (checkerUserId, _, _, _) = ExtractUserClaimsWithRole();
        var blocks = await documentRepository.GetDeptCheckerAssignedBlocksAsync(checkerUserId, ct);
        return Ok(blocks);
    }

    private int? ResolveAdminEffectiveZoneId(int roleId, int? requestedZoneId)
    {
        if (roleId == (int)MC.DMS.Domain.Enums.UserRole.DepartmentAdmin)
        {
            var zoneClaim = User.FindFirst("zone_id")?.Value;
            if (int.TryParse(zoneClaim, out var parsedZoneId) && parsedZoneId > 0)
            {
                return parsedZoneId;
            }
            return null;
        }
        return requestedZoneId;
    }



    /// <summary>

    /// Review a document as Department Checker (Approve | Reject | SendBack).

    /// </summary>

    [HttpPost("{id:int}/dept-checker-review")]

    [ProducesResponseType(StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> ReviewDeptCheckerDocument(

        int id,

        [FromBody] DeptCheckerReviewRequestDto request,

        [FromServices] IDocumentRepository documentRepository = null!,

        CancellationToken ct = default)

    {

        var (checkerUserId, _, _, _) = ExtractUserClaimsWithRole();



        if (string.IsNullOrWhiteSpace(request.Action) ||

            (request.Action != "Approve" && request.Action != "Reject" && request.Action != "SendBack"))

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",

                title: "Validation Failed",

                detail: "Action must be 'Approve', 'Reject', or 'SendBack'.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        if ((request.Action == "Reject" || request.Action == "SendBack") && string.IsNullOrWhiteSpace(request.Remarks))

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",

                title: "Validation Failed",

                detail: "Remarks are mandatory when rejecting or sending back a document.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        var success = await documentRepository.ReviewDeptCheckerDocumentAsync(

            id, checkerUserId, request.Action, request.Remarks, ct);



        if (!success)

        {

            return Problem(

                type: "https://mc-ludhiana-dms.gov.in/errors/review-failed",

                title: "Review Failed",

                detail: "Could not complete Department Checker review. Document may not be assigned to you or in valid state.",

                statusCode: StatusCodes.Status400BadRequest);

        }



        return Ok(new { success = true, message = $"Document successfully marked as {request.Action}." });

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



        var roleClaim = User.FindFirst("role")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        int.TryParse(roleClaim, out var roleId);



        // Roles with cross-department view for municipal directory & status checking

        bool isCrossDepartmentRole = roleId == (int)MC.DMS.Domain.Enums.UserRole.SuperAdmin ||

                                     roleId == (int)MC.DMS.Domain.Enums.UserRole.AgencyMaker ||

                                     roleId == (int)MC.DMS.Domain.Enums.UserRole.AgencyChecker ||

                                     roleId == (int)MC.DMS.Domain.Enums.UserRole.AgencyAdmin ||

                                     roleId == (int)MC.DMS.Domain.Enums.UserRole.DepartmentChecker ||

                                     roleId == (int)MC.DMS.Domain.Enums.UserRole.DepartmentAdmin ||

                                     roleId == (int)MC.DMS.Domain.Enums.UserRole.DepartmentHoD ||

                                     roleId == (int)MC.DMS.Domain.Enums.UserRole.Supervisor;



        int? zoneId = null;

        if (!isCrossDepartmentRole)

        {

            var zoneIdClaim = User.FindFirst("zone_id")?.Value;

            if (int.TryParse(zoneIdClaim, out var parsedZoneId) && parsedZoneId != 0)

            {

                zoneId = parsedZoneId;

            }

        }



        int? departmentId = null;

        if (!isCrossDepartmentRole)

        {

            var deptIdClaim = User.FindFirst("department_id")?.Value;

            if (int.TryParse(deptIdClaim, out var parsedDeptId) && parsedDeptId != 0)

            {

                departmentId = parsedDeptId;

            }

        }



        return (userId, zoneId, departmentId);

    }



    /// <summary>

    /// Inspects PDF and TIFF document streams to accurately detect the total number of pages.

    /// Resets stream position so subsequent operations can read the stream from offset 0.

    /// </summary>

    private static async Task<int> DetectPageCountAsync(Stream stream, string filename, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(filename)?.ToLowerInvariant();

        if (ext == ".pdf")
        {
            var originalPos = stream.CanSeek ? stream.Position : 0L;
            try
            {
                using var ms = new MemoryStream();
                if (stream.CanSeek) stream.Position = 0;
                await stream.CopyToAsync(ms, ct);

                // Layer 1: Authoritative UglyToad.PdfPig parser
                try
                {
                    ms.Position = 0;
                    using var pdf = UglyToad.PdfPig.PdfDocument.Open(ms);
                    if (pdf.NumberOfPages > 0)
                    {
                        return pdf.NumberOfPages;
                    }
                }
                catch
                {
                    // Fallback to Layer 2 if PdfPig fails on non-standard stream
                }

                // Layer 2: Raw byte scan for /Pages /Count or leaf /Type /Page objects
                ms.Position = 0;
                var rawBytes = ms.ToArray();
                var fallbackCount = ExtractPdfPageCountFromRawBytes(rawBytes);
                if (fallbackCount > 0)
                {
                    return fallbackCount;
                }

                return 1;
            }
            catch
            {
                return 1;
            }
            finally
            {
                if (stream.CanSeek) stream.Position = originalPos;
            }
        }

        if (ext == ".tif" || ext == ".tiff")
        {
            var originalPos = stream.CanSeek ? stream.Position : 0L;
            try
            {
                using var ms = new MemoryStream();
                if (stream.CanSeek) stream.Position = 0;
                await stream.CopyToAsync(ms, ct);
                ms.Position = 0;

                using var img = System.Drawing.Image.FromStream(ms);
                return Math.Max(1, img.GetFrameCount(System.Drawing.Imaging.FrameDimension.Page));
            }
            catch
            {
                return 1;
            }
            finally
            {
                if (stream.CanSeek) stream.Position = originalPos;
            }
        }

        return 1;
    }

    private static int ExtractPdfPageCountFromRawBytes(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 10) return 0;
        try
        {
            var ascii = System.Text.Encoding.ASCII.GetString(bytes);

            // 1. Match /Count inside /Type /Pages
            var countMatches = System.Text.RegularExpressions.Regex.Matches(
                ascii, @"/Type\s*/Pages\b[\s\S]*?/Count\s+(\d+)");
            if (countMatches.Count > 0)
            {
                var val = int.Parse(countMatches[^1].Groups[1].Value);
                if (val > 0) return val;
            }

            // 2. Match general /Count N
            var generalMatches = System.Text.RegularExpressions.Regex.Matches(
                ascii, @"/Count\s+(\d+)");
            if (generalMatches.Count > 0)
            {
                int maxCount = 0;
                foreach (System.Text.RegularExpressions.Match m in generalMatches)
                {
                    if (int.TryParse(m.Groups[1].Value, out var c) && c > maxCount && c < 50000)
                    {
                        maxCount = c;
                    }
                }
                if (maxCount > 0) return maxCount;
            }

            // 3. Count individual /Type /Page objects (leaf nodes)
            var pageMatches = System.Text.RegularExpressions.Regex.Matches(
                ascii, @"/Type\s*/Page\b");
            if (pageMatches.Count > 0)
            {
                return pageMatches.Count;
            }
        }
        catch
        {
            // Ignore
        }
        return 0;
    }
    /// <summary>

    /// Extracts user claims including role ID from the JWT token.

    /// </summary>

    private (int UserId, int? ZoneId, int? DepartmentId, int RoleId) ExtractUserClaimsWithRole()

    {

        var (userId, zoneId, departmentId) = ExtractUserClaims();



        var roleClaim = User.FindFirst("role")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        var roleId = 0;

        int.TryParse(roleClaim, out roleId);



        return (userId, zoneId, departmentId, roleId);

    }



    /// <summary>Get chronological audit trail for a specific document.</summary>

    [HttpGet("{id:int}/audit-trail")]

    [ProducesResponseType(typeof(PagedResult<DocumentAuditRecord>), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]

    public async Task<IActionResult> GetDocumentAuditTrail(

        int id,

        [FromQuery] int page = 1,

        [FromQuery] int pageSize = 50,

        CancellationToken ct = default)

    {

        var result = await _documentAuditService.GetDocumentTimelineAsync(id, page, pageSize, ct);

        return Ok(result);

    }



    private void LogAuditAction(

        int documentId,

        string? documentNumber,

        string actionType,

        string actionDescription,

        object? oldValues = null,

        object? newValues = null)

    {

        try

        {

            var (userId, zoneId, departmentId, roleId) = ExtractUserClaimsWithRole();

            var userName = User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value 

                        ?? User.FindFirst("name")?.Value 

                        ?? $"User #{userId}";

            var userRole = ((UserRole)roleId).ToString();

            var ip = GetClientIpAddress();

            var userAgent = Request.Headers.UserAgent.ToString();



            // Extract client geolocation headers if supplied

            double? lat = double.TryParse(Request.Headers["X-Client-Geo-Lat"].FirstOrDefault(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedLat) ? parsedLat : null;

            double? lon = double.TryParse(Request.Headers["X-Client-Geo-Long"].FirstOrDefault(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedLon) ? parsedLon : null;

            double? acc = double.TryParse(Request.Headers["X-Client-Geo-Accuracy"].FirstOrDefault(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedAcc) ? parsedAcc : null;



            var resolvedLocation = DocumentAuditService.ResolveAccessLocation(ip, lat, lon, acc);



            _ = _documentAuditService.LogActionAsync(

                documentId: documentId,

                documentNumber: documentNumber,

                userId: userId,

                userName: userName,

                userRole: userRole,

                zoneName: zoneId.HasValue ? $"Zone {zoneId}" : null,

                departmentName: departmentId.HasValue ? $"Dept {departmentId}" : null,

                actionType: actionType,

                actionDescription: actionDescription,

                ipAddress: ip,

                userAgent: userAgent,

                oldValues: oldValues,

                newValues: newValues,

                locationOrBranch: resolvedLocation,

                accessChannel: "WebPortal",

                ct: CancellationToken.None);

        }

        catch (Exception ex)

        {

            _logger.LogWarning(ex, "Failed to queue audit trail action {Action} for DocumentId {DocId}", actionType, documentId);

        }

    }



    private string GetClientIpAddress()

    {

        var forwardedFor = Request.Headers["X-Forwarded-For"].FirstOrDefault();

        if (!string.IsNullOrEmpty(forwardedFor))

        {

            var firstIp = forwardedFor.Split(',', StringSplitOptions.TrimEntries)[0];

            if (System.Net.IPAddress.TryParse(firstIp, out _))

                return firstIp;

        }

        return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "0.0.0.0";

    }



    /// <summary>

    /// Parses an uploaded Excel manifest (.xlsx/.xls) to extract File Numbers and validate them against physical DocumentIndex.

    /// Used by Maker Dual-Mode Bulk Document Upload.

    /// </summary>

    [HttpPost("parse-bulk-manifest")]
    [RequestSizeLimit(100L * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 100L * 1024 * 1024, ValueLengthLimit = int.MaxValue)]

    [Consumes("multipart/form-data")]

    [ProducesResponseType(typeof(IReadOnlyList<BulkManifestItemDto>), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> ParseBulkManifest([FromForm] IFormFile file, CancellationToken ct)

    {

        if (file == null || file.Length == 0)

        {

            return BadRequest(new ProblemDetails

            {

                Title = "No file uploaded",

                Detail = "Please provide an Excel file (.xlsx or .xls) to parse.",

                Status = StatusCodes.Status400BadRequest

            });

        }



        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();

        if (ext != ".xlsx" && ext != ".xls")

        {

            return BadRequest(new ProblemDetails

            {

                Title = "Invalid file type",

                Detail = "Only Excel spreadsheets (.xlsx, .xls) are supported.",

                Status = StatusCodes.Status400BadRequest

            });

        }



        try

        {

            await using var stream = file.OpenReadStream();

            var manifestItems = await _documentIndexExcelService.ParseUploadManifestAsync(stream, ct);

            return Ok(manifestItems);

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Failed to parse upload manifest from file {FileName}", file.FileName);

            return BadRequest(new ProblemDetails

            {

                Title = "Manifest Parsing Failed",

                Detail = ex.Message,

                Status = StatusCodes.Status400BadRequest

            });

        }

    }



    /// <summary>

    /// Validates a list of candidate file numbers extracted from folder scans against physical DocumentIndex.

    /// Used by Maker Dual-Mode Bulk Document Upload (Direct Folder Mode).

    /// </summary>

    [HttpPost("validate-manifest-numbers")]

    [Consumes("application/json")]

    [ProducesResponseType(typeof(IReadOnlyList<BulkManifestItemDto>), StatusCodes.Status200OK)]

    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]

    public async Task<IActionResult> ValidateManifestNumbers([FromBody] ValidateManifestNumbersRequestDto request, CancellationToken ct)

    {

        if (request?.FileNumbers == null || request.FileNumbers.Count == 0)

        {

            return Ok(Array.Empty<BulkManifestItemDto>());

        }



        try

        {

            var manifestItems = await _documentIndexExcelService.ValidateFileNumbersAsync(request.FileNumbers, ct);

            return Ok(manifestItems);

        }

        catch (Exception ex)

        {

            _logger.LogError(ex, "Failed to validate candidate file numbers");

            return BadRequest(new ProblemDetails

            {

                Title = "Validation Failed",

                Detail = ex.Message,

                Status = StatusCodes.Status400BadRequest

            });

        }

    }


    /// <summary>
    /// Generates an updated Excel spreadsheet reflecting the batch upload status for each document.
    /// Contains a single 'Status' column (SUCCESS, SKIPPED, or FAILED: <reason>) for seamless re-upload.
    /// </summary>
    [HttpPost("generate-bulk-upload-status-excel")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GenerateBulkUploadStatusExcel(
        [FromBody] List<MC.DMS.Application.Services.BulkManifestUploadStatusItem> items,
        CancellationToken ct)
    {
        try
        {
            var bytes = await _documentIndexExcelService.GenerateUploadStatusExcelAsync(items, ct);
            var fileName = $"Document_Upload_Status_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate bulk upload status Excel");
            return BadRequest(new ProblemDetails
            {
                Title = "Excel Generation Failed",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
    }
}



// ─────────────────────────────────────────────────────────────────────────────────────────────────



/// <summary>

/// Request DTO for document upload (multipart/form-data).

/// </summary>

public sealed record UploadDocumentRequestDto

{

    /// <summary>The document file to upload.</summary>

    public IFormFile? File { get; init; }



    /// <summary>File Number from physical intake (required for Maker flow).</summary>

    public string? FileNumber { get; init; }



    /// <summary>Document title (optional if FileNumber is provided, required otherwise).</summary>

    public string Title { get; init; } = string.Empty;



    /// <summary>Document title in Punjabi (optional).</summary>

    public string? TitlePa { get; init; }



    /// <summary>Category ID (required).</summary>

    public int? CategoryId { get; init; }



    /// <summary>Description (optional).</summary>

    public string? Description { get; init; }



    /// <summary>Comma-separated tags (optional).</summary>

    public string? Tags { get; init; }



    /// <summary>Ward ID (optional).</summary>

    public int? WardId { get; init; }



    /// <summary>Explicit department ID (optional, for Super_Admin uploading for another department).</summary>

    public int? DepartmentId { get; init; }



    /// <summary>Explicit zone ID (optional, for Super_Admin uploading for another zone).</summary>

    public int? ZoneId { get; init; }



    /// <summary>Whether to perform OCR on the uploaded document.</summary>

    public bool DoOcr { get; init; } = true;



    /// <summary>Optional suggestion/feedback from the uploader regarding OCR or classification errors (for Checker review).</summary>

    public string? CorrectionSuggestion { get; init; }



    /// <summary>Total page count detected or specified by client.</summary>

    public int? TotalPages { get; init; }



    /// <summary>Processed page count.</summary>

    public int? ProcessedPages { get; init; }

}



/// <summary>

/// Request DTO for multi-file bulk upload (multipart/form-data).

/// </summary>

public sealed record BulkUploadRequestDto

{

    /// <summary>The collection of document files to upload.</summary>

    public List<IFormFile> Files { get; init; } = new();



    /// <summary>Optional common title (if omitted, file names without extension will be used).</summary>

    public string? Title { get; init; }



    /// <summary>Document title in Punjabi (optional).</summary>

    public string? TitlePa { get; init; }



    /// <summary>Category ID (required).</summary>

    public int? CategoryId { get; init; }



    /// <summary>Description (optional).</summary>

    public string? Description { get; init; }



    /// <summary>Comma-separated tags (optional).</summary>

    public string? Tags { get; init; }



    /// <summary>Ward ID (optional).</summary>

    public int? WardId { get; init; }



    /// <summary>Explicit department ID (optional).</summary>

    public int? DepartmentId { get; init; }



    /// <summary>Explicit zone ID (optional).</summary>

    public int? ZoneId { get; init; }



    /// <summary>Whether to perform OCR on the uploaded documents.</summary>

    public bool DoOcr { get; init; } = true;

}



/// <summary>

/// Response DTO for live OCR & AI preview.

/// </summary>

public sealed record OcrPreviewResponseDto(

    string ExtractedText,

    string OcrLanguage,

    double OcrConfidence,

    string AiCategory,

    double AiConfidence,

    bool IsHandwritten,

    IReadOnlyList<string> SuggestedTags,

    string Summary);



/// <summary>

/// Response DTO for Step 2 Image Preprocessing & Quality Gatekeeping.

/// </summary>

public sealed record PreprocessDocumentResponseDto(

    string Filename,

    bool IsPassedGatekeeper,

    int QualityScore,

    double BlurScore,

    double BrightnessIndex,

    string ResolutionStatus,

    string BoundaryStatus,

    double EstimatedDeskewAngle,

    IReadOnlyList<string> RejectionReasons,

    string EnhancedBase64Image);



/// <summary>

/// Response DTO for successful document upload.

/// </summary>

public sealed record UploadDocumentResponseDto(int DocumentId);



/// <summary>

/// Request DTO for updating document metadata.

/// </summary>

public sealed record UpdateDocumentRequestDto

{

    /// <summary>Updated document title (required).</summary>

    public string Title { get; init; } = string.Empty;



    /// <summary>Updated Punjabi title (optional).</summary>

    public string? TitlePa { get; init; }



    /// <summary>Updated description (optional).</summary>

    public string? Description { get; init; }



    /// <summary>Updated category ID (required).</summary>

    public int? CategoryId { get; init; }



    /// <summary>Updated comma-separated tags (optional).</summary>

    public string? Tags { get; init; }

}

public sealed record SaveDocumentClassificationRequestDto
{
    public int? SubCategoryId { get; init; }
    public string? SectorNo { get; init; }
    public string? DocumentFileType { get; init; }
}



/// <summary>

/// Request DTO for permanent deletion (requires OTP code).

/// </summary>

public sealed record PermanentDeleteRequestDto

{

    /// <summary>OTP verification code (required).</summary>

    public string OtpCode { get; init; } = string.Empty;

}



/// <summary>

/// Request DTO for creating a share link.

/// </summary>

public sealed record ShareDocumentRequestDto

{

    /// <summary>Whether to apply redaction to the shared copy.</summary>

    public bool IsRedacted { get; init; }



    /// <summary>Optional passcode for share link access protection.</summary>

    public string? Passcode { get; init; }



    /// <summary>Expiration in days (1-30, default 7).</summary>

    public int? ExpirationDays { get; init; }



    /// <summary>Maximum number of views allowed (optional).</summary>

    public int? MaxViews { get; init; }



    /// <summary>Audience scope: 'ANYONE_WITH_PASSCODE', 'SPECIFIC_USERS', 'SPECIFIC_ROLES', 'EXTERNAL_PARTY'</summary>

    public string? TargetAudienceType { get; init; }



    /// <summary>Allowed user IDs when restricted to specific users.</summary>

    public int[]? AllowedUserIds { get; init; }



    /// <summary>Allowed role IDs when restricted to specific roles.</summary>

    public int[]? AllowedRoleIds { get; init; }



    /// <summary>Recipient phone number for external OTP verification (WhatsApp).</summary>

    public string? RecipientPhone { get; init; }



    /// <summary>Recipient email for external communication.</summary>

    public string? RecipientEmail { get; init; }



    /// <summary>Whether authentication is mandatory.</summary>

    public bool? RequireAuth { get; init; }



    /// <summary>Whether 2FA / OTP is required.</summary>

    public bool? RequireOtp { get; init; }



    /// <summary>Whether download is permitted (Strict View-Only defaults to false).</summary>

    public bool? AllowDownload { get; init; }



    /// <summary>Whether printing is permitted (defaults to false).</summary>

    public bool? AllowPrint { get; init; }

}



/// <summary>

/// Response DTO for share link creation.

/// </summary>

public sealed record ShareDocumentResponseDto(

    int ShareLinkId,

    string AccessToken,

    DateTime ExpiresAt);



/// <summary>

/// Request DTO for Agency Checker Review action.

/// </summary>

public sealed record AgencyCheckerReviewRequestDto

{

    /// <summary>'approve', 'reject', or 'remark'.</summary>

    public string Decision { get; init; } = string.Empty;



    public bool IsLegible { get; init; } = true;

    public bool IsPageCountMatched { get; init; } = true;

    public bool IsMarginAligned { get; init; } = true;

    public bool IsComplete { get; init; } = true;



    /// <summary>Mandatory rejection category if decision is 'reject'.</summary>

    public string? RejectionCategory { get; init; }



    /// <summary>Remarks / comments from the checker.</summary>

    public string? Remarks { get; init; }

}



public sealed record AssignDeptCheckerRequestDto(int DeptCheckerUserId, string? Remarks);

public sealed record AssignBlocksToCheckerRequestDto(
    int CheckerUserId,
    List<int>? WardIds,
    int? ZoneId = null,
    bool ReplaceCheckerBlocks = true);

public sealed record BackfillDocumentBlockRequestDto(int ZoneId, int WardId);



public sealed record DeptCheckerReviewRequestDto(string Action, string? Remarks);



public sealed record SubmitQcRequestDto(string? Remarks);



public sealed record ExistingIndexDocumentResponseDto(

    bool HasDocument,

    ExistingDocumentDetailsDto? Document

);



public sealed record ExistingDocumentDetailsDto(

    int Id,

    int DocIndexId,

    string FileNumber,

    string Title,

    string Filename,

    string FileExtension,

    long FileSizeBytes,

    string MimeType,

    int Version,

    string Status,

    string DigitizationStatus,

    int TotalPages,

    DateTime UploadedAt,

    DateTime UpdatedAt,

    string PreviewUrl

);







public sealed record ValidateManifestNumbersRequestDto(List<string> FileNumbers);

