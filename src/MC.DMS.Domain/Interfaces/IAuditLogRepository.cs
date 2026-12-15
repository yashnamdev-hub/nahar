using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Append-only repository contract for audit log records.
/// </summary>
public interface IAuditLogRepository
{
    Task<int> InsertAsync(
        int? userId,
        string action,
        string entityType,
        int? entityId,
        string details,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<PagedResult<AuditLogRecord>> GetPagedByUserAsync(int userId, PaginationParams pagination, CancellationToken ct = default);

    Task<PagedResult<AuditLogRecord>> GetPagedByEntityAsync(string entityType, int entityId, PaginationParams pagination, CancellationToken ct = default);

    /// <summary>
    /// Retrieves category view counts within a date range, optionally scoped by zone.
    /// Returns a dictionary mapping category ID to view count.
    /// </summary>
    Task<IReadOnlyDictionary<int, int>> GetCategoryViewCountsAsync(
        DateTime fromDate,
        DateTime toDate,
        int? zoneId = null,
        CancellationToken ct = default);

    /// <summary>
    /// Retrieves department report metrics (uploaded, scanned, indexed) within a date range.
    /// </summary>
    Task<IReadOnlyList<DepartmentReportRecord>> GetDepartmentReportAsync(
        DateTime fromDate,
        DateTime toDate,
        int? zoneId = null,
        CancellationToken ct = default);
}

/// <summary>
/// Lightweight audit log record returned from the repository layer.
/// </summary>
public sealed record AuditLogRecord
{
    public int Id { get; init; }
    public int? UserId { get; init; }
    public string Action { get; init; } = string.Empty;
    public string EntityType { get; init; } = string.Empty;
    public int? EntityId { get; init; }
    public string Details { get; init; } = string.Empty;
    public string? IpAddress { get; init; }
    public string? UserAgent { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>
/// Represents a department's document processing metrics for reporting.
/// </summary>
public sealed record DepartmentReportRecord
{
    public int DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public string? ZoneName { get; init; }
    public int DocumentsUploaded { get; init; }
    public int DocumentsScanned { get; init; }
    public int DocumentsIndexed { get; init; }
    public long TotalStorageBytes { get; init; }
}
