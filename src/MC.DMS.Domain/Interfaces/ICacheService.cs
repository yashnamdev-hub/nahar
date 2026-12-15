namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Abstraction for distributed caching operations.
/// </summary>
public interface ICacheService
{
    /// <summary>
    /// Gets a cached value by key, or null if not found or expired.
    /// </summary>
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default) where T : class;

    /// <summary>
    /// Sets a value in cache with the specified TTL.
    /// </summary>
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default) where T : class;

    /// <summary>
    /// Removes a cached value by key.
    /// </summary>
    Task RemoveAsync(string key, CancellationToken ct = default);
}
