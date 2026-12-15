using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for AI-powered document processing: OCR, classification, summarization, and batch processing.
/// </summary>
public interface IAiService
{
    /// <summary>Trigger OCR on a document — downloads from storage, extracts text, returns result.</summary>
    Task<Result<OcrCommandResult>> TriggerOcrAsync(
        int documentId, string? language, CancellationToken ct = default);

    /// <summary>AI classification of a document using its extracted text.</summary>
    Task<Result<ClassifyCommandResult>> ClassifyDocumentAsync(
        int documentId, CancellationToken ct = default);

    /// <summary>AI summarization of a document using its extracted text.</summary>
    Task<Result<SummarizeCommandResult>> SummarizeDocumentAsync(
        int documentId, string? language, CancellationToken ct = default);

    /// <summary>Batch-process multiple TIFF files with OCR.</summary>
    Task<Result<BatchProcessCommandResult>> BatchProcessAsync(
        List<BatchFileInput> files, string? language, CancellationToken ct = default);

    /// <summary>Step 3: Run the full multilingual OCR pipeline (extraction + handwritten detection + classification) and persist results.</summary>
    Task<Result<OcrPipelineResult>> RunOcrPipelineAsync(
        int documentId, string? language, CancellationToken ct = default);

    /// <summary>Retrieve persisted Step 3 OCR result for a document.</summary>
    Task<Result<OcrPipelineStoredResult>> GetOcrResultAsync(
        int documentId, CancellationToken ct = default);

    /// <summary>Retrieve persisted Step 5 AI summary for a document.</summary>
    Task<Result<SummarizeCommandResult>> GetSummaryAsync(
        int documentId, CancellationToken ct = default);
}

/// <summary>Input file for batch OCR processing.</summary>
public sealed record BatchFileInput(Stream FileStream, string Filename);

/// <summary>Result of a single-document OCR operation.</summary>
public sealed record OcrCommandResult(
    int DocumentId,
    string ExtractedText,
    string DetectedLanguage,
    double Confidence,
    bool UsedFallback);

/// <summary>Result of a document AI classification.</summary>
public sealed record ClassifyCommandResult(
    int DocumentId,
    string Classification,
    double Confidence,
    IReadOnlyList<string> SuggestedTags);

/// <summary>Result of a document AI summarization.</summary>
public sealed record SummarizeCommandResult(
    int DocumentId,
    string Summary,
    string Language,
    IReadOnlyList<string> KeyPoints);

/// <summary>Result of a batch OCR processing operation.</summary>
public sealed record BatchProcessCommandResult(
    int TotalProcessed,
    int SuccessCount,
    int FailureCount,
    IReadOnlyList<BatchItemResultDto> Items,
    TimeSpan TotalDuration);

/// <summary>Result for a single item in a batch OCR operation.</summary>
public sealed record BatchItemResultDto(
    string Filename,
    bool IsSuccess,
    double? Confidence,
    string? ErrorMessage);

// ─── Step 3 OCR Pipeline DTOs ───────────────────────────────────────────────────

/// <summary>Result of the Step 3 multilingual OCR pipeline.</summary>
public sealed record OcrPipelineResult(
    int DocumentId,
    string ExtractedText,
    string DetectedLanguage,
    double OverallConfidence,
    bool IsHandwritten,
    string DocumentType,
    double ClassificationConfidence,
    IReadOnlyList<OcrTextRegionDto> TextRegions,
    OcrPipelineMetricsDto Metrics);

/// <summary>A detected text region with bounding box and metadata.</summary>
public sealed record OcrTextRegionDto(
    string Text,
    int X, int Y, int Width, int Height,
    string DetectedLanguage,
    double Confidence,
    bool IsHandwritten);

/// <summary>Processing metrics for the Step 3 OCR pipeline.</summary>
public sealed record OcrPipelineMetricsDto(
    long OcrExtractionMs,
    long ClassificationMs,
    long TotalMs,
    int TotalRegions,
    int HandwrittenRegions,
    int PrintedRegions);

/// <summary>Stored OCR result retrieved from database.</summary>
public sealed record OcrPipelineStoredResult(
    int DocumentId,
    string? ExtractedText,
    string? OcrLanguage,
    double? OcrConfidence,
    string? AiClassification,
    double? AiConfidence);
