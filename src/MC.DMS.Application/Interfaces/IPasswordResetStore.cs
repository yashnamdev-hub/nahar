namespace MC.DMS.Application.Interfaces;

/// <summary>
/// Service contract for managing password reset OTP sessions and reset tokens in Redis.
/// </summary>
public interface IPasswordResetStore
{
    /// <summary>
    /// Stores a password reset OTP session in Redis with a 10-minute TTL.
    /// </summary>
    Task StoreResetOtpAsync(Guid sessionId, int userId, string code, CancellationToken ct = default);

    /// <summary>
    /// Retrieves password reset session data from Redis.
    /// Returns null if session has expired or does not exist.
    /// </summary>
    Task<PasswordResetSession?> GetSessionAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>
    /// Increments the attempt counter for a password reset OTP session.
    /// </summary>
    Task IncrementAttemptsAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>
    /// Marks the password reset session as verified and stores a generated single-use reset token.
    /// </summary>
    Task MarkAsVerifiedAsync(Guid sessionId, string resetToken, CancellationToken ct = default);

    /// <summary>
    /// Invalidates (removes) a password reset session from Redis.
    /// </summary>
    Task InvalidateSessionAsync(Guid sessionId, CancellationToken ct = default);
}

/// <summary>
/// Represents a stored password reset session.
/// </summary>
public sealed record PasswordResetSession(
    int UserId,
    string Code,
    int Attempts,
    bool IsVerified,
    string? ResetToken,
    DateTime CreatedAt);
