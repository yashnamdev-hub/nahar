using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for ward (block) CRUD operations.
/// </summary>
public interface IWardRepository
{
    Task<WardRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<WardWithCountRecord>> GetAllWithCountsAsync(
        int? zoneId = null,
        bool includeInactive = false,
        CancellationToken ct = default);

    Task<PagedResult<WardRecord>> GetPagedAsync(
        PaginationParams pagination,
        WardFilterParams? filter = null,
        CancellationToken ct = default);

    Task<bool> ExistsByNameAsync(int zoneId, string name, int? excludeId = null, CancellationToken ct = default);

    Task<int> CreateAsync(int zoneId, int wardNumber, string? name, CancellationToken ct = default, int createdBy = 0);

    Task<bool> UpdateAsync(int id, int wardNumber, string? name, CancellationToken ct = default, int? zoneId = null, bool? isActive = null, int updatedBy = 0);

    Task<bool> ActivateAsync(int id, CancellationToken ct = default);

    Task<bool> DeactivateAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// Filter parameters for ward queries.
/// </summary>
public sealed record WardFilterParams
{
    public int? ZoneId { get; init; }
    public bool? IsActive { get; init; }
}

/// <summary>
/// Lightweight ward record returned from the repository layer.
/// </summary>
public sealed record WardRecord
{
    public int Id { get; init; }
    public int ZoneId { get; init; }
    public string? ZoneName { get; init; }
    public int WardNumber { get; init; }
    public string? Name { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>
/// Ward (block) record including zone name and document count.
/// </summary>
public sealed record WardWithCountRecord
{
    public int Id { get; init; }
    public int ZoneId { get; init; }
    public string? ZoneName { get; init; }
    public int WardNumber { get; init; }
    public string? Name { get; init; }
    public bool IsActive { get; init; }
    public int DocumentCount { get; init; }
    public DateTime? CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}
