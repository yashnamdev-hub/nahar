namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Represents a single metadata field extracted from a document by the OCR/AI extraction engine.
/// </summary>
public sealed record ExtractedMetadataField(
    int FieldId,
    string FieldName,
    string FieldLabel,
    string? Value,
    decimal Confidence);

/// <summary>
/// Result of document-type-specific metadata extraction.
/// </summary>
public sealed record DocumentMetadataExtractionResult(
    int DocumentId,
    int CategoryId,
    string? CategoryName,
    decimal OverallConfidence,
    IReadOnlyList<ExtractedMetadataField> Fields,
    string? Summary);

/// <summary>
/// Specialized extraction service that inspects a document's OCR/ICR content and image
/// against its configured category metadata schema, extracting targeted key-value pairs.
/// </summary>
public interface IDocumentMetadataExtractor
{
    /// <summary>
    /// Extracts target metadata fields for a document according to its category schema definition.
    /// </summary>
    Task<DocumentMetadataExtractionResult> ExtractMetadataAsync(
        int documentId,
        int? categoryId = null,
        CancellationToken ct = default);

    /// <summary>
    /// Extracts target metadata fields and automatically persists them into [dms].[DocumentMetadata].
    /// </summary>
    Task<DocumentMetadataExtractionResult> ExtractAndPersistMetadataAsync(
        int documentId,
        int userId,
        int? categoryId = null,
        CancellationToken ct = default);
}
