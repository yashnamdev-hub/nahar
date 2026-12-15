namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for document retention policy records.
/// </summary>
public interface IRetentionPolicyRepository
{
    Task<RetentionPolicyRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<RetentionPolicyRecord>> GetAllActiveAsync(CancellationToken ct = default);

    Task<RetentionPolicyRecord?> GetByCategoryIdAsync(int categoryId, CancellationToken ct = default);

    Task<int> CreateAsync(int categoryId, int retentionDays, string action, int createdBy, CancellationToken ct = default);

    Task<bool> UpdateAsync(int id, int retentionDays, string action, bool isActive, CancellationToken ct = default);

    Task<bool> DeactivateAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// Lightweight retention policy record returned from the repository layer.
/// </summary>
public sealed record RetentionPolicyRecord
{
    public int Id { get; init; }
    public int CategoryId { get; init; }
    public int RetentionDays { get; init; }
    public string Action { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public int CreatedBy { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}
