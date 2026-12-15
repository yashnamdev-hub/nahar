using MC.DMS.Domain.Interfaces;

namespace MC.DMS.Application.Models;

/// <summary>
/// Report types available for export and query.
/// </summary>
public enum ReportType
{
    UserActivity,
    CategoryUsage,
    DepartmentStats,
    AdminUserProductivity,
    DepartmentProgress,
    DailyIntakeVsRejection
}

/// <summary>
/// Export file formats.
/// </summary>
public enum ExportFormat
{
    Pdf,
    Excel,
    Xml
}

/// <summary>
/// Result of a report export operation.
/// </summary>
public sealed record ReportExportResult
{
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required byte[] FileContent { get; init; }
}

/// <summary>
/// Represents a category's access metrics ranked by view count.
/// </summary>
public sealed record CategoryReportRecord
{
    public int CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public string? CategoryNamePa { get; init; }
    public int ViewCount { get; init; }
    public int DocumentCount { get; init; }
    public int Rank { get; init; }
}

/// <summary>
/// Represents a single user's activity metrics for the specified date range.
/// </summary>
public sealed record UserActivityRecord
{
    public int UserId { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string? DepartmentName { get; init; }
    public string? ZoneName { get; init; }
    public int LoginCount { get; init; }
    public int DocumentsAccessed { get; init; }
    public int ActionsPerformed { get; init; }
    public DateTime? LastLoginAt { get; init; }
}
