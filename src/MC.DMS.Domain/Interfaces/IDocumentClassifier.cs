namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Service contract for AI-powered document classification.
/// Uses extracted text to determine the document category.
/// </summary>
public interface IDocumentClassifier
{
    /// <summary>
    /// Classifies a document based on its extracted text content and original image (for Vision models).
    /// </summary>
    Task<ClassificationResult> ClassifyAsync(string extractedText, byte[] imageBytes, string? filename = null, CancellationToken ct = default);
}

/// <summary>
/// Result of a document classification operation from a Multimodal LLM.
/// </summary>
public sealed record ClassificationResult(
    string Category,
    string DocumentType,
    string Language,
    decimal Confidence,
    string Summary,
    Dictionary<string, string> Fields,
    IReadOnlyList<string> Keywords);
