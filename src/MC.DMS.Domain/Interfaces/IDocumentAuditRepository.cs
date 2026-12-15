using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Record representing an immutable document audit trail entry.
/// </summary>
public sealed record DocumentAuditRecord
{
    public long AuditTrailId { get; init; }
    public int DocumentId { get; init; }
    public string? DocumentNumber { get; init; }
    public int? UserId { get; init; }
    public string? UserName { get; init; }
    public string? UserRole { get; init; }
    public string? ZoneName { get; init; }
    public string? DepartmentName { get; init; }
    public string ActionType { get; init; } = string.Empty;
    public string ActionDescription { get; init; } = string.Empty;
    public string? OldValues { get; init; }
    public string? NewValues { get; init; }
    public string IpAddress { get; init; } = string.Empty;
    public string? UserAgent { get; init; }
    public string? LocationOrBranch { get; init; }
    public string AccessChannel { get; init; } = "WebPortal";
    public DateTime CreatedAt { get; init; }
}

/// <summary>
/// Repository interface for document-level audit logging and compliance queries.
/// </summary>
public interface IDocumentAuditRepository
{
    Task<long> InsertAsync(
        int documentId,
        string? documentNumber,
        int? userId,
        string? userName,
        string? userRole,
        string? zoneName,
        string? departmentName,
        string actionType,
        string actionDescription,
        string? oldValues,
        string? newValues,
        string ipAddress,
        string? userAgent,
        string? locationOrBranch = null,
        string accessChannel = "WebPortal",
        CancellationToken ct = default);

    Task<PagedResult<DocumentAuditRecord>> GetByDocumentAsync(
        int documentId,
        PaginationParams pagination,
        CancellationToken ct = default);

    Task<PagedResult<DocumentAuditRecord>> GetPagedAsync(
        DateTime? fromDate,
        DateTime? toDate,
        int? userId,
        string? actionType,
        string? zoneName,
        string? departmentName,
        string? searchTerm,
        PaginationParams pagination,
        CancellationToken ct = default);
}
