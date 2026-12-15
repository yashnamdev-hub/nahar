using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a login history record for a user.
/// </summary>
public class LoginHistory
{
    public int Id { get; private set; }
    public UserId UserId { get; private set; }
    public DateTime LoginAt { get; private set; }
    public DateTime? LogoutAt { get; private set; }
    public string? IpAddress { get; private set; }
    public bool IsSuccessful { get; private set; }
    public string? FailureReason { get; private set; }
    public int? SessionDurationMinutes { get; private set; }

    private LoginHistory() { }

    /// <summary>
    /// Creates a new successful LoginHistory entry.
    /// </summary>
    public static LoginHistory CreateSuccessful(UserId userId, string? ipAddress = null)
    {
        return new LoginHistory
        {
            Id = 0,
            UserId = userId,
            LoginAt = DateTime.UtcNow,
            LogoutAt = null,
            IpAddress = ipAddress?.Trim(),
            IsSuccessful = true,
            FailureReason = null,
            SessionDurationMinutes = null
        };
    }

    /// <summary>
    /// Creates a new failed LoginHistory entry.
    /// </summary>
    public static LoginHistory CreateFailed(UserId userId, string failureReason, string? ipAddress = null)
    {
        if (string.IsNullOrWhiteSpace(failureReason))
            throw new ArgumentException("Failure reason cannot be empty for a failed login.", nameof(failureReason));

        return new LoginHistory
        {
            Id = 0,
            UserId = userId,
            LoginAt = DateTime.UtcNow,
            LogoutAt = null,
            IpAddress = ipAddress?.Trim(),
            IsSuccessful = false,
            FailureReason = failureReason.Trim(),
            SessionDurationMinutes = null
        };
    }

    /// <summary>
    /// Reconstitutes a LoginHistory from persistence.
    /// </summary>
    public static LoginHistory Reconstitute(
        int id, UserId userId, DateTime loginAt, DateTime? logoutAt,
        string? ipAddress, bool isSuccessful, string? failureReason,
        int? sessionDurationMinutes)
    {
        return new LoginHistory
        {
            Id = id,
            UserId = userId,
            LoginAt = loginAt,
            LogoutAt = logoutAt,
            IpAddress = ipAddress,
            IsSuccessful = isSuccessful,
            FailureReason = failureReason,
            SessionDurationMinutes = sessionDurationMinutes
        };
    }

    /// <summary>
    /// Records the logout and calculates session duration.
    /// </summary>
    public void RecordLogout()
    {
        LogoutAt = DateTime.UtcNow;
        SessionDurationMinutes = (int)(LogoutAt.Value - LoginAt).TotalMinutes;
    }
}
