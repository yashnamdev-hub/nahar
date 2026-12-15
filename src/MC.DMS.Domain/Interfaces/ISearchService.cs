using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Service contract for full-text search via ElasticSearch.
/// </summary>
public interface ISearchService
{
    /// <summary>
    /// Indexes a document for full-text search.
    /// </summary>
    Task IndexDocumentAsync(SearchDocument document, CancellationToken ct = default);

    /// <summary>
    /// Removes a document from the search index.
    /// </summary>
    Task RemoveDocumentAsync(int documentId, CancellationToken ct = default);

    /// <summary>
    /// Performs a full-text search with optional filters and returns paged results.
    /// </summary>
    Task<PagedResult<SearchHit>> SearchAsync(SearchQuery query, PaginationParams pagination, CancellationToken ct = default);

    /// <summary>
    /// Returns auto-complete suggestions for a partial search query.
    /// </summary>
    Task<IReadOnlyList<string>> GetSuggestionsAsync(SearchSuggestionsQuery query, CancellationToken ct = default);
}

/// <summary>
/// Document representation for search indexing.
/// </summary>
public sealed record SearchDocument
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? TitlePa { get; init; }
    public string Filename { get; init; } = string.Empty;
    public string? ExtractedText { get; init; }
    public string? Category { get; init; }
    public int DepartmentId { get; init; }
    public int ZoneId { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public DateTime CreatedAt { get; init; }
}

/// <summary>
/// Parameters for performing a full-text search.
/// </summary>
public sealed record SearchQuery
{
    public required string Text { get; init; }
    public string? Language { get; init; }
    public int? CategoryId { get; init; }
    public string? Status { get; init; }
    public string? FileType { get; init; }
    public int? ZoneId { get; init; }
    public int? DepartmentId { get; init; }
    public DateTime? FromDate { get; init; }
    public DateTime? ToDate { get; init; }
    public string SortBy { get; init; } = "relevance";
}

/// <summary>
/// Parameters for retrieving search suggestions (auto-complete).
/// </summary>
public sealed record SearchSuggestionsQuery
{
    public required string PartialText { get; init; }
    public int? ZoneId { get; init; }
    public int? DepartmentId { get; init; }
    public int MaxSuggestions { get; init; } = 10;
}

/// <summary>
/// A single search hit result with relevance score.
/// </summary>
public sealed record SearchHit
{
    public int DocumentId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Filename { get; init; } = string.Empty;
    public string? Category { get; init; }
    public string? Status { get; init; }
    public string? FileType { get; init; }
    public long FileSizeBytes { get; init; }
    public DateTime CreatedAt { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public string? Highlight { get; init; }
    public double Score { get; init; }
}
