using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Application.Services;

public interface IDocumentAuditService
{
    Task LogActionAsync(
        int documentId,
        string? documentNumber,
        int? userId,
        string? userName,
        string? userRole,
        string? zoneName,
        string? departmentName,
        string actionType,
        string actionDescription,
        string ipAddress,
        string? userAgent = null,
        object? oldValues = null,
        object? newValues = null,
        string? locationOrBranch = null,
        string accessChannel = "WebPortal",
        CancellationToken ct = default);

    Task<PagedResult<DocumentAuditRecord>> GetDocumentTimelineAsync(
        int documentId,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default);

    Task<PagedResult<DocumentAuditRecord>> GetComplianceAuditLogAsync(
        DateTime? fromDate,
        DateTime? toDate,
        int? userId,
        string? actionType,
        string? zoneName,
        string? departmentName,
        string? searchTerm,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<byte[]> ExportComplianceAuditLogToExcelAsync(
        DateTime? fromDate,
        DateTime? toDate,
        int? userId,
        string? actionType,
        string? zoneName,
        string? departmentName,
        string? searchTerm,
        CancellationToken ct = default);
}
