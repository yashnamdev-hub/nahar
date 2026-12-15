namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Service contract for AI-powered document summarization.
/// </summary>
public interface IDocumentSummarizer
{
    /// <summary>
    /// Generates a concise summary of a document's text content.
    /// </summary>
    Task<SummaryResult> SummarizeAsync(string extractedText, string? language = null, CancellationToken ct = default);
}

/// <summary>
/// Result of a document summarization operation.
/// </summary>
public sealed record SummaryResult(
    string Summary,
    string Language,
    IReadOnlyList<string> KeyPoints);
