using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles AI-powered document processing: OCR, classification, summarization, metadata extraction, and batch TIFF-to-PDF.
/// All endpoints require authentication.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class AIController : ControllerBase
{
    private readonly IAiService _aiService;
    private readonly IDocumentMetadataExtractor _metadataExtractor;
    private readonly ILogger<AIController> _logger;

    /// <summary>
    /// Accepted OCR language options.
    /// </summary>
    private static readonly HashSet<string> AcceptedLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "english", "punjabi", "mixed"
    };

    /// <summary>
    /// Accepted file extensions for batch TIFF processing.
    /// </summary>
    private static readonly HashSet<string> AcceptedBatchExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".tiff", ".tif"
    };

    public AIController(
        IAiService aiService,
        IDocumentMetadataExtractor metadataExtractor,
        ILogger<AIController> logger)
    {
        _aiService = aiService;
        _metadataExtractor = metadataExtractor;
        _logger = logger;
    }

    /// <summary>
    /// Trigger manual OCR on a previously uploaded document with language selection.
    /// Supports English, Punjabi, and Mixed language modes.
    /// </summary>
    [HttpPost("ocr")]
    [ProducesResponseType(typeof(OcrResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> TriggerOcr([FromBody] OcrRequestDto request, CancellationToken ct)
    {
        var userId = ExtractUserId();

        // Validate language
        var language = request.Language ?? "english";
        if (!AcceptedLanguages.Contains(language))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: $"Language '{language}' is not supported. Accepted values: English, Punjabi, Mixed.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        _logger.LogInformation(
            "Manual OCR triggered by user {UserId} for document {DocumentId} with language {Language}",
            userId, request.DocumentId, language);

        var result = await _aiService.TriggerOcrAsync(request.DocumentId, language, ct);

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
                type: "https://mc-ludhiana-dms.gov.in/errors/ocr-failed",
                title: "OCR Processing Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new OcrResponseDto
        {
            DocumentId = result.Value.DocumentId,
            ExtractedText = result.Value.ExtractedText,
            DetectedLanguage = result.Value.DetectedLanguage,
            Confidence = (decimal)result.Value.Confidence,
            UsedFallback = result.Value.UsedFallback
        };

        return Ok(response);
    }

    /// <summary>
    /// Trigger AI classification on a document. Returns suggested category and confidence score.
    /// </summary>
    [HttpPost("classify")]
    [ProducesResponseType(typeof(ClassifyResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ClassifyDocument([FromBody] ClassifyRequestDto request, CancellationToken ct)
    {
        var userId = ExtractUserId();

        _logger.LogInformation(
            "AI classification triggered by user {UserId} for document {DocumentId}",
            userId, request.DocumentId);

        var result = await _aiService.ClassifyDocumentAsync(request.DocumentId, ct);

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
                type: "https://mc-ludhiana-dms.gov.in/errors/classification-failed",
                title: "Classification Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new ClassifyResponseDto
        {
            DocumentId = result.Value.DocumentId,
            Classification = result.Value.Classification,
            Confidence = (decimal)result.Value.Confidence,
            SuggestedTags = result.Value.SuggestedTags
        };

        return Ok(response);
    }

    /// <summary>
    /// Generate an AI summary of a document's content.
    /// Supports English, Punjabi, and Bilingual summary output.
    /// </summary>
    [HttpPost("summarize")]
    [ProducesResponseType(typeof(SummarizeResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> SummarizeDocument([FromBody] SummarizeRequestDto request, CancellationToken ct)
    {
        var userId = ExtractUserId();

        _logger.LogInformation(
            "AI summarization triggered by user {UserId} for document {DocumentId}",
            userId, request.DocumentId);

        var result = await _aiService.SummarizeDocumentAsync(request.DocumentId, request.Language, ct);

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
                type: "https://mc-ludhiana-dms.gov.in/errors/summarization-failed",
                title: "Summarization Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new SummarizeResponseDto
        {
            DocumentId = result.Value.DocumentId,
            Summary = result.Value.Summary,
            Language = result.Value.Language,
            KeyPoints = result.Value.KeyPoints
        };

        return Ok(response);
    }

    /// <summary>
    /// Retrieves a persisted AI summary for a document.
    /// </summary>
    [HttpGet("summary/{documentId:int}")]
    [ProducesResponseType(typeof(SummarizeResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetSummary([FromRoute] int documentId, CancellationToken ct)
    {
        var userId = ExtractUserId();
        
        var result = await _aiService.GetSummaryAsync(documentId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                title: "Summary Not Found",
                detail: result.Error,
                statusCode: StatusCodes.Status404NotFound);
        }

        var response = new SummarizeResponseDto
        {
            DocumentId = result.Value.DocumentId,
            Summary = result.Value.Summary,
            Language = result.Value.Language,
            KeyPoints = result.Value.KeyPoints
        };

        return Ok(response);
    }

    /// <summary>
    /// Batch-process multiple TIFF files: convert to searchable PDF with OCR text layer.
    /// </summary>
    [HttpPost("batch-process")]
    [RequestSizeLimit(200 * 1024 * 1024)] // 200MB for batch uploads
    [ProducesResponseType(typeof(BatchProcessResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> BatchProcess(
        [FromForm] BatchProcessRequestDto request,
        CancellationToken ct)
    {
        var userId = ExtractUserId();

        // Validate files presence
        if (request.Files is null || request.Files.Count == 0)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "At least one TIFF file is required for batch processing.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        // Validate all files are TIFF
        foreach (var file in request.Files)
        {
            var extension = Path.GetExtension(file.FileName);
            if (string.IsNullOrWhiteSpace(extension) || !AcceptedBatchExtensions.Contains(extension))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/invalid-file-type",
                    title: "Invalid File Type",
                    detail: $"File '{file.FileName}' is not a TIFF file. Only .tiff/.tif files are accepted for batch processing.",
                    statusCode: StatusCodes.Status400BadRequest);
            }
        }

        // Validate language
        var language = request.Language ?? "english";
        if (!AcceptedLanguages.Contains(language))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: $"Language '{language}' is not supported. Accepted values: English, Punjabi, Mixed.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        _logger.LogInformation(
            "Batch processing triggered by user {UserId}: {FileCount} files, language={Language}",
            userId, request.Files.Count, language);

        var files = request.Files
            .Select(f => new BatchFileInput(f.OpenReadStream(), f.FileName))
            .ToList();

        var result = await _aiService.BatchProcessAsync(files, language, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/batch-process-failed",
                title: "Batch Processing Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new BatchProcessResponseDto
        {
            TotalProcessed = result.Value.TotalProcessed,
            SuccessCount = result.Value.SuccessCount,
            FailureCount = result.Value.FailureCount,
            TotalDurationMs = (long)result.Value.TotalDuration.TotalMilliseconds,
            Items = result.Value.Items.Select(i => new BatchItemDto
            {
                Filename = i.Filename,
                IsSuccess = i.IsSuccess,
                Confidence = (decimal?)i.Confidence,
                ErrorMessage = i.ErrorMessage
            }).ToList()
        };

        return Ok(response);
    }

    // ─── Helper Methods ───────────────────────────────────────────────────────────

    /// <summary>
    /// Extracts the authenticated user's ID from the JWT token.
    /// </summary>
    private int ExtractUserId()
    {
        var userIdClaim = User.FindFirst("sub")?.Value;
        if (!int.TryParse(userIdClaim, out var userId))
        {
            throw new UnauthorizedAccessException("User identity could not be resolved from token.");
        }

        return userId;
    }

    // ─── Step 3: Multilingual OCR Pipeline ──────────────────────────────────────

    /// <summary>
    /// Run the full Step 3 Multilingual OCR Pipeline on a document:
    /// text extraction with bounding boxes, handwritten/printed detection,
    /// and MC Ludhiana municipal document type classification.
    /// Results are persisted to the database via ADO.NET.
    /// </summary>
    [HttpPost("ocr/process/{documentId:int}")]
    [ProducesResponseType(typeof(OcrPipelineResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RunOcrPipeline(
        [FromRoute] int documentId,
        [FromBody] OcrPipelineRequestDto? request,
        CancellationToken ct)
    {
        var userId = ExtractUserId();
        var language = request?.Language ?? "mixed";

        if (!AcceptedLanguages.Contains(language) && !string.Equals(language, "hindi", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: $"Language '{language}' is not supported. Accepted: English, Punjabi, Hindi, Mixed.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        _logger.LogInformation(
            "Step 3 OCR Pipeline triggered by user {UserId} for document {DocumentId} with language {Language}",
            userId, documentId, language);

        var result = await _aiService.RunOcrPipelineAsync(documentId, language, ct);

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
                type: "https://mc-ludhiana-dms.gov.in/errors/ocr-pipeline-failed",
                title: "Step 3 OCR Pipeline Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var v = result.Value;
        var response = new OcrPipelineResponseDto
        {
            DocumentId = v.DocumentId,
            ExtractedText = v.ExtractedText,
            DetectedLanguage = v.DetectedLanguage,
            OverallConfidence = v.OverallConfidence,
            IsHandwritten = v.IsHandwritten,
            DocumentType = v.DocumentType,
            ClassificationConfidence = v.ClassificationConfidence,
            TextRegions = v.TextRegions.Select(r => new OcrTextRegionResponseDto
            {
                Text = r.Text,
                X = r.X,
                Y = r.Y,
                Width = r.Width,
                Height = r.Height,
                DetectedLanguage = r.DetectedLanguage,
                Confidence = r.Confidence,
                IsHandwritten = r.IsHandwritten
            }).ToList(),
            Metrics = new OcrPipelineMetricsResponseDto
            {
                OcrExtractionMs = v.Metrics.OcrExtractionMs,
                ClassificationMs = v.Metrics.ClassificationMs,
                TotalMs = v.Metrics.TotalMs,
                TotalRegions = v.Metrics.TotalRegions,
                HandwrittenRegions = v.Metrics.HandwrittenRegions,
                PrintedRegions = v.Metrics.PrintedRegions
            }
        };

        return Ok(response);
    }

    /// <summary>
    /// Retrieve the persisted Step 3 OCR result for a document.
    /// </summary>
    [HttpGet("ocr/result/{documentId:int}")]
    [ProducesResponseType(typeof(OcrStoredResultResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetOcrResult(
        [FromRoute] int documentId,
        CancellationToken ct)
    {
        var result = await _aiService.GetOcrResultAsync(documentId, ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                title: "OCR Result Not Found",
                detail: result.Error,
                statusCode: StatusCodes.Status404NotFound);
        }

        var v = result.Value;
        return Ok(new OcrStoredResultResponseDto
        {
            DocumentId = v.DocumentId,
            ExtractedText = v.ExtractedText,
            OcrLanguage = v.OcrLanguage,
            OcrConfidence = v.OcrConfidence,
            AiClassification = v.AiClassification,
            AiConfidence = v.AiConfidence
        });
    }

    /// <summary>
    /// Document-type-specific metadata extraction using OCR and Gemini AI.
    /// Extracts targeted fields defined in [master].[DocumentCategoryMetadata] for the document's category.
    /// Optionally persists the extracted fields directly into [dms].[DocumentMetadata].
    /// </summary>
    [HttpPost("extract-metadata/{documentId:int}")]
    [ProducesResponseType(typeof(DocumentMetadataExtractionResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ExtractDocumentMetadata(
        [FromRoute] int documentId,
        [FromQuery] int? categoryId = null,
        [FromQuery] bool autoSave = false,
        CancellationToken ct = default)
    {
        var userId = ExtractUserId();

        _logger.LogInformation(
            "Targeted metadata extraction requested by user {UserId} for document {DocumentId} (Category: {CategoryId}, AutoSave: {AutoSave})",
            userId, documentId, categoryId, autoSave);

        try
        {
            var result = autoSave
                ? await _metadataExtractor.ExtractAndPersistMetadataAsync(documentId, userId, categoryId, ct)
                : await _metadataExtractor.ExtractMetadataAsync(documentId, categoryId, ct);

            var response = new DocumentMetadataExtractionResponseDto
            {
                DocumentId = result.DocumentId,
                CategoryId = result.CategoryId,
                CategoryName = result.CategoryName,
                OverallConfidence = result.OverallConfidence,
                Summary = result.Summary,
                Fields = result.Fields.Select(f => new ExtractedMetadataFieldResponseDto
                {
                    FieldId = f.FieldId,
                    FieldName = f.FieldName,
                    FieldLabel = f.FieldLabel,
                    Value = f.Value,
                    Confidence = f.Confidence
                }).ToList()
            };

            return Ok(response);
        }
        catch (KeyNotFoundException knf)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/not-found",
                title: "Document Not Found",
                detail: knf.Message,
                statusCode: StatusCodes.Status404NotFound);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to extract metadata for document {DocumentId}", documentId);
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/extraction-failed",
                title: "Metadata Extraction Failed",
                detail: ex.Message,
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}

// ─── Request/Response DTOs ──────────────────────────────────────────────────────

/// <summary>
/// Response DTO for document-type-specific metadata extraction.
/// </summary>
public sealed record DocumentMetadataExtractionResponseDto
{
    public int DocumentId { get; init; }
    public int CategoryId { get; init; }
    public string? CategoryName { get; init; }
    public decimal OverallConfidence { get; init; }
    public string? Summary { get; init; }
    public IReadOnlyList<ExtractedMetadataFieldResponseDto> Fields { get; init; } = Array.Empty<ExtractedMetadataFieldResponseDto>();
}

/// <summary>
/// Individual extracted field item with confidence score.
/// </summary>
public sealed record ExtractedMetadataFieldResponseDto
{
    public int FieldId { get; init; }
    public string FieldName { get; init; } = string.Empty;
    public string FieldLabel { get; init; } = string.Empty;
    public string? Value { get; init; }
    public decimal Confidence { get; init; }
}

/// <summary>
/// Request DTO for triggering manual OCR.
/// </summary>
public sealed record OcrRequestDto
{
    /// <summary>Document ID to run OCR on.</summary>
    public int DocumentId { get; init; }

    /// <summary>Language for OCR processing: "english", "punjabi", or "mixed". Defaults to "english".</summary>
    public string? Language { get; init; }
}

/// <summary>
/// Response DTO for OCR processing result.
/// </summary>
public sealed record OcrResponseDto
{
    /// <summary>Document ID that was processed.</summary>
    public int DocumentId { get; init; }

    /// <summary>Extracted text content.</summary>
    public string ExtractedText { get; init; } = string.Empty;

    /// <summary>Detected language of the text.</summary>
    public string DetectedLanguage { get; init; } = string.Empty;

    /// <summary>OCR confidence score (0-100).</summary>
    public decimal Confidence { get; init; }

    /// <summary>Whether the fallback OCR engine (Azure AI) was used.</summary>
    public bool UsedFallback { get; init; }
}

/// <summary>
/// Request DTO for triggering AI classification.
/// </summary>
public sealed record ClassifyRequestDto
{
    /// <summary>Document ID to classify.</summary>
    public int DocumentId { get; init; }
}

/// <summary>
/// Response DTO for classification result.
/// </summary>
public sealed record ClassifyResponseDto
{
    /// <summary>Document ID that was classified.</summary>
    public int DocumentId { get; init; }

    /// <summary>Suggested classification/category name.</summary>
    public string Classification { get; init; } = string.Empty;

    /// <summary>Confidence score (0-100).</summary>
    public decimal Confidence { get; init; }

    /// <summary>Suggested tags based on document content.</summary>
    public IReadOnlyList<string> SuggestedTags { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Request DTO for triggering AI summarization.
/// </summary>
public sealed record SummarizeRequestDto
{
    /// <summary>Document ID to summarize.</summary>
    public int DocumentId { get; init; }

    /// <summary>Desired summary language: "english", "punjabi", or "bilingual". Defaults to document language.</summary>
    public string? Language { get; init; }
}

/// <summary>
/// Response DTO for summarization result.
/// </summary>
public sealed record SummarizeResponseDto
{
    /// <summary>Document ID that was summarized.</summary>
    public int DocumentId { get; init; }

    /// <summary>Generated summary text.</summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>Language of the generated summary.</summary>
    public string Language { get; init; } = string.Empty;

    /// <summary>Key points extracted from the document.</summary>
    public IReadOnlyList<string> KeyPoints { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Request DTO for batch TIFF-to-PDF processing with OCR (multipart/form-data).
/// </summary>
public sealed record BatchProcessRequestDto
{
    /// <summary>TIFF files to process.</summary>
    public IFormFileCollection? Files { get; init; }

    /// <summary>Language for OCR processing: "english", "punjabi", or "mixed". Defaults to "english".</summary>
    public string? Language { get; init; }
}

/// <summary>
/// Response DTO for batch processing result.
/// </summary>
public sealed record BatchProcessResponseDto
{
    /// <summary>Total number of files processed.</summary>
    public int TotalProcessed { get; init; }

    /// <summary>Number of successful conversions.</summary>
    public int SuccessCount { get; init; }

    /// <summary>Number of failed conversions.</summary>
    public int FailureCount { get; init; }

    /// <summary>Total processing duration in milliseconds.</summary>
    public long TotalDurationMs { get; init; }

    /// <summary>Per-file processing results.</summary>
    public IReadOnlyList<BatchItemDto> Items { get; init; } = Array.Empty<BatchItemDto>();
}

/// <summary>
/// Individual file result within batch processing.
/// </summary>
public sealed record BatchItemDto
{
    /// <summary>Original filename.</summary>
    public string Filename { get; init; } = string.Empty;

    /// <summary>Whether processing succeeded.</summary>
    public bool IsSuccess { get; init; }

    /// <summary>OCR confidence score (null if failed).</summary>
    public decimal? Confidence { get; init; }

    /// <summary>Error message (null if successful).</summary>
    public string? ErrorMessage { get; init; }
}

// ─── Step 3 OCR Pipeline DTOs ───────────────────────────────────────────────────

/// <summary>Request DTO for the Step 3 OCR Pipeline.</summary>
public sealed record OcrPipelineRequestDto
{
    /// <summary>Language hint: "english", "punjabi", "hindi", or "mixed". Defaults to "mixed".</summary>
    public string? Language { get; init; }
}

/// <summary>Full response from the Step 3 Multilingual OCR Pipeline.</summary>
public sealed record OcrPipelineResponseDto
{
    public int DocumentId { get; init; }
    public string ExtractedText { get; init; } = string.Empty;
    public string DetectedLanguage { get; init; } = string.Empty;
    public double OverallConfidence { get; init; }
    public bool IsHandwritten { get; init; }
    public string DocumentType { get; init; } = string.Empty;
    public double ClassificationConfidence { get; init; }
    public IReadOnlyList<OcrTextRegionResponseDto> TextRegions { get; init; } = Array.Empty<OcrTextRegionResponseDto>();
    public OcrPipelineMetricsResponseDto Metrics { get; init; } = new();
}

/// <summary>A detected text region with bounding box coordinates.</summary>
public sealed record OcrTextRegionResponseDto
{
    public string Text { get; init; } = string.Empty;
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public string DetectedLanguage { get; init; } = string.Empty;
    public double Confidence { get; init; }
    public bool IsHandwritten { get; init; }
}

/// <summary>Processing performance metrics for the Step 3 pipeline.</summary>
public sealed record OcrPipelineMetricsResponseDto
{
    public long OcrExtractionMs { get; init; }
    public long ClassificationMs { get; init; }
    public long TotalMs { get; init; }
    public int TotalRegions { get; init; }
    public int HandwrittenRegions { get; init; }
    public int PrintedRegions { get; init; }
}

/// <summary>Stored OCR result from the database.</summary>
public sealed record OcrStoredResultResponseDto
{
    public int DocumentId { get; init; }
    public string? ExtractedText { get; init; }
    public string? OcrLanguage { get; init; }
    public double? OcrConfidence { get; init; }
    public string? AiClassification { get; init; }
    public double? AiConfidence { get; init; }
}

