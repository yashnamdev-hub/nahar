using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for ward CRUD operations.
/// </summary>
public interface IWardRepository
{
    Task<WardRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<PagedResult<WardRecord>> GetPagedAsync(
        PaginationParams pagination,
        WardFilterParams? filter = null,
        CancellationToken ct = default);

    Task<int> CreateAsync(int zoneId, int wardNumber, string? name, CancellationToken ct = default);

    Task<bool> UpdateAsync(int id, int wardNumber, string? name, CancellationToken ct = default);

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
    public int WardNumber { get; init; }
    public string? Name { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}
