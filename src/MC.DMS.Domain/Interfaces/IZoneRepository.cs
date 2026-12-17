namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for zone CRUD operations using stored procedures.
/// </summary>
public interface IZoneRepository
{
    Task<ZoneWithCountRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<ZoneWithCountRecord>> GetAllWithCountsAsync(bool includeInactive = false, CancellationToken ct = default);

    Task<bool> ExistsByNameAsync(string name, int? excludeId = null, CancellationToken ct = default);

    Task<bool> ExistsByCodeAsync(string code, int? excludeId = null, CancellationToken ct = default);

    Task<int> CreateAsync(string name, string? code, int createdBy, CancellationToken ct = default);

    Task<bool> UpdateAsync(int id, string name, string? code, bool isActive, int updatedBy, CancellationToken ct = default);

    Task<ZoneDeleteResult> DeleteOrDeactivateAsync(int id, int updatedBy, CancellationToken ct = default);
}

public sealed record ZoneWithCountRecord
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Code { get; init; }
    public bool IsActive { get; init; }
    public int WardCount { get; init; }
    public int DocumentCount { get; init; }
    public DateTime? CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public sealed record ZoneDeleteResult(bool Found, bool HardDeleted, int WardsAffected);
