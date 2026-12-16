using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for category CRUD operations.
/// </summary>
public interface ICategoryRepository
{
    Task<CategoryRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<CategoryRecord>> GetAllActiveAsync(CancellationToken ct = default);

    Task<PagedResult<CategoryRecord>> GetPagedAsync(PaginationParams pagination, CancellationToken ct = default);

    Task<int> CreateAsync(string name, string? namePa, string? description, string colorCode, CancellationToken ct = default, int? departmentId = null);

    Task<bool> UpdateAsync(int id, string name, string? namePa, string? description, string colorCode, bool isActive, CancellationToken ct = default, int? departmentId = null);

    Task<bool> DeactivateAsync(int id, CancellationToken ct = default);

    Task<bool> ExistsByNameAsync(string name, int? departmentId, int? excludeId = null, CancellationToken ct = default);

    Task<IReadOnlyList<CategoryWithCountRecord>> GetAllWithDocumentCountAsync(CancellationToken ct = default);

    Task<IReadOnlyList<CategoryWithCountRecord>> GetAllWithDocumentCountAsync(int? departmentId, bool includeInactive = false, CancellationToken ct = default);
}

/// <summary>
/// Category record including associated document count.
/// </summary>
public sealed record CategoryWithCountRecord
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? NamePa { get; init; }
    public string? Description { get; init; }
    public string ColorCode { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public int DocumentCount { get; init; }
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>
/// Lightweight category record returned from the repository layer.
/// </summary>
public sealed record CategoryRecord
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? NamePa { get; init; }
    public string? Description { get; init; }
    public string ColorCode { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}
