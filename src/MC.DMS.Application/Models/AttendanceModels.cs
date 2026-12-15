namespace MC.DMS.Application.Models;

/// <summary>
/// Represents a single staff member's attendance record for a given date.
/// </summary>
public sealed record AttendanceRecord
{
    public int UserId { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string? DepartmentName { get; init; }
    public string? ZoneName { get; init; }
    public bool IsLoggedInToday { get; init; }
    public DateTime? LoginTime { get; init; }
    public DateTime? LastActiveTime { get; init; }
    public string? IpAddress { get; init; }
}

/// <summary>
/// Contains the count of unique users logged in today.
/// </summary>
public sealed record PresentTodayResult(int Count, DateTime AsOfDate);
