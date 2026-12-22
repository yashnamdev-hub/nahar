namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for sub-category CRUD operations using [master].[sp_SubCategory_CRUD].
/// </summary>
public interface ISubCategoryRepository
{
    Task<SubCategoryRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<SubCategoryRecord>> GetAllActiveAsync(CancellationToken ct = default);

    Task<IReadOnlyList<SubCategoryWithCountRecord>> GetAllWithDocumentCountAsync(
        int? categoryId = null,
        int? departmentId = null,
        bool includeInactive = false,
        CancellationToken ct = default);

    Task<bool> ExistsByNameAsync(int categoryId, string name, int? excludeId = null, CancellationToken ct = default);

    Task<int> CreateAsync(int categoryId, string name, string? description, CancellationToken ct = default);

    Task<bool> UpdateAsync(int id, string name, string? description, bool isActive, int? categoryId = null, CancellationToken ct = default);

    Task<bool> DeactivateAsync(int id, CancellationToken ct = default);
}

public sealed record SubCategoryWithCountRecord
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public bool IsActive { get; init; }
    public int DocumentCount { get; init; }
    public int CategoryId { get; init; }
    public string? CategoryName { get; init; }
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public sealed record SubCategoryRecord
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public bool IsActive { get; init; }
    public int CategoryId { get; init; }
    public string? CategoryName { get; init; }
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}
