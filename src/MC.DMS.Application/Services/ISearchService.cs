using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for all search operations.
/// </summary>
public interface ISearchService
{
    /// <summary>Full-text search with filters, sort, and role-based zone/department scoping.</summary>
    Task<Result<PagedResult<SearchHit>>> FullTextSearchAsync(
        string queryText, int? categoryId, string? status, string? fileType,
        DateTime? fromDate, DateTime? toDate, string sortBy,
        PaginationParams pagination, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default);

    /// <summary>Auto-complete suggestions based on partial search input.</summary>
    Task<Result<IReadOnlyList<string>>> GetSuggestionsAsync(
        string partialText, int maxSuggestions, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default);
}
