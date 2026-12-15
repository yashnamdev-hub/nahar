using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for Deed Register operations.
/// </summary>
public interface IDeedService
{
    /// <summary>Get a paged list of deed records with optional text search and zone scoping.</summary>
    Task<Result<PagedResult<DeedRecordEntry>>> GetDeedsAsync(
        PaginationParams pagination, string? searchText, int? zoneId,
        CancellationToken ct = default);

    /// <summary>Create a new deed record and attach documents to it.</summary>
    Task<Result<int>> CreateDeedRecordAsync(
        string deedNumber, string grantorName, string granteeName,
        DateTime recordedDate, string? bookNumber, string? pageNumber,
        string? propertyDescription, int zoneId, int? wardId,
        int createdBy, List<int> documentIds,
        CancellationToken ct = default);
}
