namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Service contract for Step 3 of the Document AI Pipeline: Multilingual OCR Engine &amp; Document Classifier.
/// Performs OCR extraction with bounding boxes, handwritten/printed detection, and municipal document type classification.
/// Supports English (eng), Punjabi/Gurmukhi (pan), and Hindi (hin).
/// </summary>
public interface IOcrProcessingService
{
    /// <summary>
    /// Performs full Step 3 OCR processing on a document image:
    /// 1. Multilingual text extraction with per-region bounding boxes and confidence scores.
    /// 2. Handwritten vs. Printed classification per text region.
    /// 3. Municipal document type classification (Stamp Paper, Sale Deed, Property Tax, etc.).
    /// </summary>
    Task<OcrProcessingResult> PerformOcrAsync(
        int documentId,
        Stream imageStream,
        string languageHint = "mixed",
        CancellationToken ct = default);
}

// ─── Result Models ──────────────────────────────────────────────────────────────

/// <summary>
/// Complete result of the Step 3 OCR processing pipeline.
/// </summary>
public sealed record OcrProcessingResult(
    int DocumentId,
    string ExtractedText,
    string DetectedLanguage,
    double OverallConfidence,
    bool IsHandwritten,
    ClassificationResult DocumentClassification,
    IReadOnlyList<TextRegion> TextRegions,
    OcrProcessingMetrics Metrics,
    string EngineUsed = "Tesseract");

/// <summary>
/// A single detected text region with bounding box coordinates and per-region metadata.
/// </summary>
public sealed record TextRegion(
    string Text,
    TextBoundingBox BoundingBox,
    string DetectedLanguage,
    double Confidence,
    bool IsHandwritten);

/// <summary>
/// Bounding box coordinates for a detected text region (pixel coordinates from top-left origin).
/// </summary>
public sealed record TextBoundingBox(
    int X,
    int Y,
    int Width,
    int Height);

/// <summary>
/// Result of the municipal document type classification step.
/// </summary>
public sealed record OcrClassificationResult(
    string DocumentType,
    double Confidence,
    IReadOnlyList<string> SuggestedCategories);

/// <summary>
/// Known MC Ludhiana municipal document types for classification.
/// </summary>
public static class MunicipalDocumentTypes
{
    public const string StampPaper500 = "Stamp Paper (₹500)";
    public const string StampPaper1000 = "Stamp Paper (₹1000)";
    public const string SaleDeed = "Sale Deed";
    public const string PropertyTax = "Property Tax";
    public const string Notice = "Notice";
    public const string Receipt = "Receipt";
    public const string MunicipalForm = "Municipal Form";
    public const string Unknown = "Unknown";

    public static readonly IReadOnlyList<string> All = new[]
    {
        StampPaper500, StampPaper1000, SaleDeed, PropertyTax,
        Notice, Receipt, MunicipalForm, Unknown
    };
}

/// <summary>
/// Processing performance metrics for Step 3 OCR.
/// </summary>
public sealed record OcrProcessingMetrics(
    TimeSpan OcrExtractionDuration,
    TimeSpan ClassificationDuration,
    TimeSpan TotalDuration,
    int TotalRegionsDetected,
    int HandwrittenRegionCount,
    int PrintedRegionCount);
