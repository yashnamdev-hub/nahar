namespace MC.DMS.Domain.Events;

/// <summary>
/// Raised when a user account is locked due to exceeding failed login attempts.
/// </summary>
public sealed record UserLockedEvent(
    int UserId,
    int FailedAttempts,
    DateTime LockedUntil,
    DateTime OccurredAt);
