namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for persisting and retrieving Step 3 OCR processing results.
/// Implemented by AdoOcrRepository in the Infrastructure layer using direct ADO.NET.
/// </summary>
public interface IOcrResultRepository
{
    /// <summary>
    /// Persists the Step 3 OCR processing result to the database.
    /// Updates the documents table and inserts an audit log entry.
    /// </summary>
    Task SaveOcrResultAsync(int documentId, OcrProcessingResult result, CancellationToken ct = default);

    /// <summary>
    /// Retrieves the stored OCR result columns for a document.
    /// </summary>
    Task<OcrStoredResult?> GetOcrResultAsync(int documentId, CancellationToken ct = default);
}

/// <summary>
/// DTO representing the stored OCR result columns read from the documents table.
/// </summary>
public sealed record OcrStoredResult(
    int DocumentId,
    string? ExtractedText,
    string? OcrLanguage,
    double? OcrConfidence,
    string? AiClassification,
    double? AiConfidence);
