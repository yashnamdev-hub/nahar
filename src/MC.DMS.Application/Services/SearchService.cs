using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements full-text search operations, consolidating the former
/// FullTextSearchQueryHandler and GetSearchSuggestionsQueryHandler.
/// Delegates to the ISearchService infrastructure (ElasticSearch / tsvector fallback).
/// </summary>
public sealed class SearchService : ISearchService
{
    // The Domain ISearchService handles the actual ElasticSearch / tsvector logic.
    // This Application SearchService is the entry point from controllers.
    private readonly MC.DMS.Domain.Interfaces.ISearchService _searchInfrastructure;

    public SearchService(MC.DMS.Domain.Interfaces.ISearchService searchInfrastructure)
    {
        _searchInfrastructure = searchInfrastructure;
    }

    /// <inheritdoc/>
    public async Task<Result<PagedResult<SearchHit>>> FullTextSearchAsync(
        string queryText, int? categoryId, string? status, string? fileType,
        DateTime? fromDate, DateTime? toDate, string sortBy,
        PaginationParams pagination, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default)
    {
        var searchQuery = new SearchQuery
        {
            Text = queryText,
            CategoryId = categoryId,
            Status = status,
            FileType = fileType,
            ZoneId = callerZoneId,
            DepartmentId = callerDepartmentId,
            FromDate = fromDate,
            ToDate = toDate,
            SortBy = sortBy
        };

        var result = await _searchInfrastructure.SearchAsync(searchQuery, pagination, ct);
        return Result<PagedResult<SearchHit>>.Success(result);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<string>>> GetSuggestionsAsync(
        string partialText, int maxSuggestions, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(partialText))
            return Result<IReadOnlyList<string>>.Success(Array.Empty<string>());

        var suggestionsQuery = new SearchSuggestionsQuery
        {
            PartialText = partialText,
            ZoneId = callerZoneId,
            DepartmentId = callerDepartmentId,
            MaxSuggestions = maxSuggestions
        };

        var suggestions = await _searchInfrastructure.GetSuggestionsAsync(suggestionsQuery, ct);
        return Result<IReadOnlyList<string>>.Success(suggestions);
    }
}
