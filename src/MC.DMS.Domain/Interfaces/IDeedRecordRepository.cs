using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for deed records and deed-document associations.
/// </summary>
public interface IDeedRecordRepository
{
    Task<DeedRecordEntry?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<DeedRecordEntry?> GetByDeedNumberAsync(string deedNumber, CancellationToken ct = default);

    Task<PagedResult<DeedRecordEntry>> GetPagedAsync(PaginationParams pagination, int? zoneId = null, CancellationToken ct = default);

    Task<PagedResult<DeedRecordEntry>> SearchAsync(string searchText, PaginationParams pagination, CancellationToken ct = default);

    Task<int> CreateAsync(CreateDeedParams deed, CancellationToken ct = default);

    Task<bool> UpdateAsync(int id, UpdateDeedParams deed, CancellationToken ct = default);

    Task<bool> DeleteAsync(int id, CancellationToken ct = default);

    Task<bool> AttachDocumentAsync(int deedId, int documentId, CancellationToken ct = default);

    Task<bool> DetachDocumentAsync(int deedId, int documentId, CancellationToken ct = default);

    Task<IReadOnlyList<int>> GetAttachedDocumentIdsAsync(int deedId, CancellationToken ct = default);
}

/// <summary>
/// Lightweight deed record returned from the repository layer.
/// </summary>
public sealed record DeedRecordEntry
{
    public int Id { get; init; }
    public string DeedNumber { get; init; } = string.Empty;
    public string GrantorName { get; init; } = string.Empty;
    public string GranteeName { get; init; } = string.Empty;
    public DateTime RecordedDate { get; init; }
    public string? BookNumber { get; init; }
    public string? PageNumber { get; init; }
    public string? PropertyDescription { get; init; }
    public int? ZoneId { get; init; }
    public int? WardId { get; init; }
    public int CreatedBy { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>
/// Parameters for creating a new deed record.
/// </summary>
public sealed record CreateDeedParams
{
    public required string DeedNumber { get; init; }
    public required string GrantorName { get; init; }
    public required string GranteeName { get; init; }
    public required DateOnly RecordedDate { get; init; }
    public string? BookNumber { get; init; }
    public string? PageNumber { get; init; }
    public string? PropertyDescription { get; init; }
    public int? ZoneId { get; init; }
    public int? WardId { get; init; }
    public required int CreatedBy { get; init; }
}

/// <summary>
/// Parameters for updating an existing deed record.
/// </summary>
public sealed record UpdateDeedParams
{
    public required string DeedNumber { get; init; }
    public required string GrantorName { get; init; }
    public required string GranteeName { get; init; }
    public required DateOnly RecordedDate { get; init; }
    public string? BookNumber { get; init; }
    public string? PageNumber { get; init; }
    public string? PropertyDescription { get; init; }
    public int? ZoneId { get; init; }
    public int? WardId { get; init; }
}
