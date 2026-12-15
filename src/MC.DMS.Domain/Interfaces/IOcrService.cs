namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Service contract for Optical Character Recognition (OCR) processing.
/// Supports English and Punjabi/Gurmukhi text extraction with batch processing.
/// </summary>
public interface IOcrService
{
    /// <summary>
    /// Extracts text from a document file stream using OCR.
    /// Detects language regions and returns text with confidence score.
    /// Falls back to Azure AI Document Intelligence for low-confidence results.
    /// </summary>
    Task<OcrResult> ExtractTextAsync(Stream fileStream, string filename, string? languageHint = null, CancellationToken ct = default);

    /// <summary>
    /// Processes multiple files in batch with progress tracking.
    /// </summary>
    Task<BatchOcrResult> ProcessBatchAsync(
        IEnumerable<OcrBatchItem> items,
        IProgress<BatchOcrProgress>? progress = null,
        CancellationToken ct = default);
}

/// <summary>
/// Supported OCR languages.
/// </summary>
public enum OcrLanguage
{
    English,
    Punjabi
}

/// <summary>
/// Result of an OCR text extraction operation.
/// </summary>
public sealed record OcrResult(
    string ExtractedText,
    string DetectedLanguage,
    decimal Confidence,
    bool UsedFallback = false);

/// <summary>
/// Input item for batch OCR processing.
/// </summary>
public sealed record OcrBatchItem(
    Stream FileStream,
    string Filename,
    string? LanguageHint = null);

/// <summary>
/// Result of a batch OCR processing operation.
/// </summary>
public sealed record BatchOcrResult(
    IReadOnlyList<BatchOcrItemResult> Results,
    int TotalProcessed,
    int SuccessCount,
    int FailureCount,
    TimeSpan TotalDuration);

/// <summary>
/// Individual item result within a batch OCR operation.
/// </summary>
public sealed record BatchOcrItemResult(
    string Filename,
    OcrResult? Result,
    string? ErrorMessage,
    bool IsSuccess);

/// <summary>
/// Progress information for batch OCR processing.
/// </summary>
public sealed record BatchOcrProgress(
    int TotalItems,
    int CompletedItems,
    string CurrentFilename,
    BatchOcrItemStatus Status);

/// <summary>
/// Status of an individual item in batch processing.
/// </summary>
public enum BatchOcrItemStatus
{
    Queued,
    Processing,
    Completed,
    Failed
}
