namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for persisting Step 4 (Classification) and Step 5 (Summarization) AI results.
/// </summary>
public interface IAiResultRepository
{
    /// <summary>
    /// Persists the high-confidence LLM classification result to the document table
    /// and logs the action. Also adds suggested tags.
    /// </summary>
    Task SaveClassificationAsync(int documentId, ClassificationResult result, CancellationToken ct = default);

    /// <summary>
    /// Persists the generated LLM summary and extracted entities to the summaries table
    /// and logs the action.
    /// </summary>
    Task SaveSummaryAsync(int documentId, SummaryResult result, CancellationToken ct = default);

    /// <summary>
    /// Retrieves the most recent AI summary for a given document.
    /// </summary>
    Task<SummaryResult?> GetSummaryAsync(int documentId, CancellationToken ct = default);
}
