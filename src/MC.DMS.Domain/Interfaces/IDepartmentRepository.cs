namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for department (main category) CRUD operations against [master].[Department].
/// </summary>
public interface IDepartmentRepository
{
    Task<DepartmentWithCountRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<DepartmentWithCountRecord>> GetAllWithCountsAsync(bool includeInactive = false, CancellationToken ct = default);

    Task<bool> ExistsByNameAsync(string name, int? excludeId = null, CancellationToken ct = default);

    Task<bool> ExistsByCodeAsync(string code, int? excludeId = null, CancellationToken ct = default);

    Task<int> CreateAsync(string name, string? code, int? zoneId, int createdBy, CancellationToken ct = default);

    Task<bool> UpdateAsync(int id, string name, string? code, int? zoneId, bool isActive, int updatedBy, CancellationToken ct = default);

    Task<DepartmentDeleteResult> DeleteOrDeactivateAsync(int id, int updatedBy, CancellationToken ct = default);
}

/// <summary>
/// Department (main category) record including sub-category and document counts.
/// </summary>
public sealed record DepartmentWithCountRecord
{
    public int Id { get; init; }
    public int? ZoneId { get; init; }
    public string? ZoneName { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Code { get; init; }
    public bool IsActive { get; init; }
    public int CategoryCount { get; init; }
    public int DocumentCount { get; init; }
    public DateTime? CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

/// <summary>
/// Result of removing or deactivating a department.
/// </summary>
public sealed record DepartmentDeleteResult(bool Found, bool HardDeleted, int CategoriesAffected);
