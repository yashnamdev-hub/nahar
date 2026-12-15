namespace MC.DMS.Application.Interfaces;

/// <summary>
/// Service contract for managing 2FA verification sessions in Redis.
/// </summary>
public interface ITwoFactorService
{
    /// <summary>
    /// Stores a 2FA code in Redis with a 5-minute TTL.
    /// </summary>
    Task StoreCodeAsync(Guid sessionId, int userId, string code, CancellationToken ct = default);

    /// <summary>
    /// Retrieves the 2FA session data from Redis.
    /// Returns null if session has expired or does not exist.
    /// </summary>
    Task<TwoFactorSession?> GetSessionAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>
    /// Increments the attempt counter for a 2FA session.
    /// </summary>
    Task IncrementAttemptsAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>
    /// Invalidates (removes) a 2FA session from Redis.
    /// </summary>
    Task InvalidateSessionAsync(Guid sessionId, CancellationToken ct = default);
}

/// <summary>
/// Represents a stored 2FA verification session.
/// </summary>
public sealed record TwoFactorSession(
    int UserId,
    string Code,
    int Attempts,
    DateTime CreatedAt);
