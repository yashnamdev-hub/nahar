namespace MC.DMS.Application.Interfaces;

/// <summary>
/// Service contract for managing user sessions.
/// </summary>
public interface ISessionService
{
    /// <summary>
    /// Creates a new session for the user with sliding expiration.
    /// </summary>
    Task<string> CreateSessionAsync(int userId, int roleId, int? zoneId, int? departmentId, CancellationToken ct = default);

    /// <summary>
    /// Refreshes the sliding expiration on an active session, updating last activity.
    /// </summary>
    Task<bool> RefreshSessionAsync(string sessionId, CancellationToken ct = default);

    /// <summary>
    /// Checks whether a session is still active (not expired due to idle timeout).
    /// </summary>
    Task<bool> IsSessionActiveAsync(string sessionId, CancellationToken ct = default);

    /// <summary>
    /// Invalidates (removes) a session, e.g., on logout or idle timeout.
    /// </summary>
    Task InvalidateSessionAsync(string sessionId, CancellationToken ct = default);

    /// <summary>
    /// Invalidates all active sessions for a user (e.g., on account deactivation or logout).
    /// </summary>
    Task InvalidateAllUserSessionsAsync(int userId, CancellationToken ct = default);
}
