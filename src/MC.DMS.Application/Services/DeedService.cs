using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements Deed Register operations, consolidating the former
/// GetDeedsQueryHandler and CreateDeedRecordCommandHandler.
/// </summary>
public sealed class DeedService : IDeedService
{
    private readonly IDeedRecordRepository _deedRepository;

    public DeedService(IDeedRecordRepository deedRepository)
    {
        _deedRepository = deedRepository;
    }

    /// <inheritdoc/>
    public async Task<Result<PagedResult<DeedRecordEntry>>> GetDeedsAsync(
        PaginationParams pagination, string? searchText, int? zoneId, CancellationToken ct = default)
    {
        PagedResult<DeedRecordEntry> result;

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            // Search by deed_number, grantor, or grantee
            result = await _deedRepository.SearchAsync(searchText, pagination, ct);
        }
        else
        {
            // Paged list with optional zone scoping
            result = await _deedRepository.GetPagedAsync(pagination, zoneId, ct);
        }

        return Result<PagedResult<DeedRecordEntry>>.Success(result);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> CreateDeedRecordAsync(
        string deedNumber, string grantorName, string granteeName,
        DateTime recordedDate, string? bookNumber, string? pageNumber,
        string? propertyDescription, int zoneId, int? wardId,
        int createdBy, List<int> documentIds, CancellationToken ct = default)
    {
        // Check for duplicate deed number
        var existing = await _deedRepository.GetByDeedNumberAsync(deedNumber, ct);
        if (existing is not null)
            return Result<int>.Failure($"A deed record with number '{deedNumber}' already exists.");

        var createParams = new CreateDeedParams
        {
            DeedNumber = deedNumber,
            GrantorName = grantorName,
            GranteeName = granteeName,
            RecordedDate = DateOnly.FromDateTime(recordedDate),
            BookNumber = bookNumber,
            PageNumber = pageNumber,
            PropertyDescription = propertyDescription,
            ZoneId = zoneId,
            WardId = wardId,
            CreatedBy = createdBy
        };

        var deedId = await _deedRepository.CreateAsync(createParams, ct);

        // Attach documents to the deed record
        foreach (var documentId in documentIds)
        {
            await _deedRepository.AttachDocumentAsync(deedId, documentId, ct);
        }

        return Result<int>.Success(deedId);
    }
}
