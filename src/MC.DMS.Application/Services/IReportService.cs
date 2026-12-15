using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for report generation and export operations.
/// </summary>
public interface IReportService
{
    Task<Result<IReadOnlyList<UserActivityRecord>>> GetUserActivityReportAsync(
        DateTime fromDate, DateTime toDate, int? zoneId, int? departmentId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<CategoryReportRecord>>> GetCategoryReportAsync(
        DateTime fromDate, DateTime toDate, int? zoneId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<DepartmentReportRecord>>> GetDepartmentReportAsync(
        DateTime fromDate, DateTime toDate, int? zoneId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<AdminUserProductivityRecord>>> GetAdminUserProductivityReportAsync(
        DateTime? fromDate, DateTime? toDate, int? userId, int? roleId, int? departmentId, int? zoneId, bool? isActive, string? searchText,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<DepartmentProgressRecord>>> GetDepartmentProgressReportAsync(
        DateTime? fromDate, DateTime? toDate, int? zoneId,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<DailyIntakeVsRejectionRecord>>> GetDailyIntakeVsRejectionReportAsync(
        DateTime? fromDate, DateTime? toDate, int? departmentId, int? zoneId,
        CancellationToken ct = default);

    Task<Result<ReportExportResult>> ExportReportAsync(
        ReportType reportType, ExportFormat format,
        DateTime fromDate, DateTime toDate,
        int? departmentId, int? zoneId, int requestedBy,
        CancellationToken ct = default);

    Task<Result<ScannedByStatsReportResult>> GetScannedByStatsAsync(
        DateTime? fromDate, DateTime? toDate, string? searchText, DateTime? exactScanDate, int? createdBy = null,
        CancellationToken ct = default);

    Task<byte[]> ExportScannedByStatsToExcelAsync(
        DateTime? fromDate, DateTime? toDate, string? searchText, DateTime? exactScanDate, int? createdBy = null,
        string? viewMode = null, CancellationToken ct = default);

    Task<Result<ScannedFilesPagedResult>> GetScannedFileListAsync(
        string? scanBy, DateTime? scanDate, DateTime? fromDate, DateTime? toDate, string? searchText,
        int page, int pageSize, int? createdBy = null,
        CancellationToken ct = default);

    Task<byte[]> ExportScannedFilesToExcelAsync(
        string? scanBy, DateTime? scanDate, DateTime? fromDate, DateTime? toDate, string? searchText,
        int? createdBy = null,
        CancellationToken ct = default);
}
