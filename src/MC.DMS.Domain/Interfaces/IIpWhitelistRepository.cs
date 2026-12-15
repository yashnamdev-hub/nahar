namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for IP whitelist records.
/// </summary>
public interface IIpWhitelistRepository
{
    Task<IReadOnlyList<IpWhitelistRecord>> GetAllActiveAsync(CancellationToken ct = default);

    Task<bool> IsIpAllowedAsync(string ipAddress, CancellationToken ct = default);

    Task<int> AddAsync(string ipAddress, string? description, int addedBy, CancellationToken ct = default);

    Task<bool> DeactivateAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// Lightweight IP whitelist record returned from the repository layer.
/// </summary>
public sealed record IpWhitelistRecord
{
    public int Id { get; init; }
    public string IpAddress { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int AddedBy { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
}
