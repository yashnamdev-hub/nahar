using System.Globalization;
using System.Xml.Linq;
using ClosedXML.Excel;
using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements all report generation and export operations, consolidating the former
/// GetUserActivityReport, GetCategoryReport, GetDepartmentReport, and ExportReport handlers.
/// </summary>
public sealed class ReportService : IReportService
{
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly ILoginHistoryRepository _loginHistoryRepository;
    private readonly IUserRepository _userRepository;
    private readonly IDocumentRepository _documentRepository;
    private readonly IDocumentIndexRepository _documentIndexRepository;

    public ReportService(
        IAuditLogRepository auditLogRepository,
        ICategoryRepository categoryRepository,
        ILoginHistoryRepository loginHistoryRepository,
        IUserRepository userRepository,
        IDocumentRepository documentRepository,
        IDocumentIndexRepository documentIndexRepository)
    {
        _auditLogRepository = auditLogRepository;
        _categoryRepository = categoryRepository;
        _loginHistoryRepository = loginHistoryRepository;
        _userRepository = userRepository;
        _documentRepository = documentRepository;
        _documentIndexRepository = documentIndexRepository;
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<UserActivityRecord>>> GetUserActivityReportAsync(
        DateTime fromDate, DateTime toDate, int? zoneId, int? departmentId, CancellationToken ct = default)
    {
        var users = await _userRepository.GetAllForReportAsync(zoneId, departmentId, ct);
        var results = new List<UserActivityRecord>();

        foreach (var user in users)
        {
            var loginHistory = await _loginHistoryRepository.GetByUserAsync(
                user.Id, new PaginationParams(1, int.MaxValue), fromDate, toDate, ct);

            var auditLogs = await _auditLogRepository.GetPagedByUserAsync(
                user.Id, new PaginationParams(1, int.MaxValue), ct);

            var filteredLogs = auditLogs.Items
                .Where(a => a.CreatedAt >= fromDate && a.CreatedAt <= toDate)
                .ToList();

            results.Add(new UserActivityRecord
            {
                UserId = user.Id,
                FullName = user.FullName,
                DepartmentName = user.DepartmentName,
                ZoneName = user.ZoneName,
                LoginCount = (int)loginHistory.TotalCount,
                DocumentsAccessed = filteredLogs.Count(a => a.EntityType == "Document" &&
                    (a.Action == "View" || a.Action == "Download")),
                ActionsPerformed = filteredLogs.Count,
                LastLoginAt = loginHistory.Items
                    .Where(l => l.IsSuccessful)
                    .OrderByDescending(l => l.LoginAt)
                    .FirstOrDefault()?.LoginAt
            });
        }

        return Result<IReadOnlyList<UserActivityRecord>>.Success(results.AsReadOnly());
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<CategoryReportRecord>>> GetCategoryReportAsync(
        DateTime fromDate, DateTime toDate, int? zoneId, CancellationToken ct = default)
    {
        var categories = await _categoryRepository.GetAllWithDocumentCountAsync(ct);
        var categoryViewCounts = await _auditLogRepository.GetCategoryViewCountsAsync(fromDate, toDate, zoneId, ct);

        var records = categories
            .Select(c => new CategoryReportRecord
            {
                CategoryId = c.Id,
                CategoryName = c.Name,
                CategoryNamePa = c.NamePa,
                ViewCount = categoryViewCounts.TryGetValue(c.Id, out var count) ? count : 0,
                DocumentCount = c.DocumentCount
            })
            .OrderByDescending(r => r.ViewCount)
            .Select((r, index) => r with { Rank = index + 1 })
            .ToList()
            .AsReadOnly();

        return Result<IReadOnlyList<CategoryReportRecord>>.Success(records);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<DepartmentReportRecord>>> GetDepartmentReportAsync(
        DateTime fromDate, DateTime toDate, int? zoneId, CancellationToken ct = default)
    {
        var records = await _auditLogRepository.GetDepartmentReportAsync(fromDate, toDate, zoneId, ct);
        return Result<IReadOnlyList<DepartmentReportRecord>>.Success(records);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<AdminUserProductivityRecord>>> GetAdminUserProductivityReportAsync(
        DateTime? fromDate, DateTime? toDate, int? userId, int? roleId, int? departmentId, int? zoneId, bool? isActive, string? searchText,
        CancellationToken ct = default)
    {
        var records = await _documentRepository.GetAdminUserProductivityReportAsync(
            fromDate, toDate, userId, roleId, departmentId, zoneId, isActive, searchText, ct);
        return Result<IReadOnlyList<AdminUserProductivityRecord>>.Success(records);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<DepartmentProgressRecord>>> GetDepartmentProgressReportAsync(
        DateTime? fromDate, DateTime? toDate, int? zoneId,
        CancellationToken ct = default)
    {
        var records = await _documentRepository.GetDepartmentProgressReportAsync(fromDate, toDate, zoneId, ct);
        return Result<IReadOnlyList<DepartmentProgressRecord>>.Success(records);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<DailyIntakeVsRejectionRecord>>> GetDailyIntakeVsRejectionReportAsync(
        DateTime? fromDate, DateTime? toDate, int? departmentId, int? zoneId,
        CancellationToken ct = default)
    {
        var records = await _documentRepository.GetDailyIntakeVsRejectionReportAsync(fromDate, toDate, departmentId, zoneId, ct);
        return Result<IReadOnlyList<DailyIntakeVsRejectionRecord>>.Success(records);
    }

    /// <inheritdoc/>
    public async Task<Result<ReportExportResult>> ExportReportAsync(
        ReportType reportType, ExportFormat format,
        DateTime fromDate, DateTime toDate,
        int? departmentId, int? zoneId, int requestedBy,
        CancellationToken ct = default)
    {
        byte[] content;
        string fileName;
        string contentType;

        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");

        switch (reportType)
        {
            case ReportType.UserActivity:
                var userActivityResult = await GetUserActivityReportAsync(fromDate, toDate, zoneId, departmentId, ct);
                content = SerializeReport(userActivityResult.Value!, format, "User Activity Report");
                fileName = $"UserActivityReport_{timestamp}";
                break;

            case ReportType.CategoryUsage:
                var categoryResult = await GetCategoryReportAsync(fromDate, toDate, zoneId, ct);
                content = SerializeReport(categoryResult.Value!, format, "Category Usage Report");
                fileName = $"CategoryUsageReport_{timestamp}";
                break;

            case ReportType.DepartmentStats:
                var departmentResult = await GetDepartmentReportAsync(fromDate, toDate, zoneId, ct);
                content = SerializeReport(departmentResult.Value!, format, "Department Statistics Report");
                fileName = $"DepartmentStatsReport_{timestamp}";
                break;

            case ReportType.AdminUserProductivity:
                var adminResult = await GetAdminUserProductivityReportAsync(fromDate, toDate, null, null, departmentId, zoneId, null, null, ct);
                content = SerializeReport(adminResult.Value!, format, "Admin User Productivity Report");
                fileName = $"AdminUserProductivityReport_{timestamp}";
                break;

            case ReportType.DepartmentProgress:
                var deptProgResult = await GetDepartmentProgressReportAsync(fromDate, toDate, zoneId, ct);
                content = SerializeReport(deptProgResult.Value!, format, "Department Progress Report");
                fileName = $"DepartmentProgressReport_{timestamp}";
                break;

            case ReportType.DailyIntakeVsRejection:
                var dailyResult = await GetDailyIntakeVsRejectionReportAsync(fromDate, toDate, departmentId, zoneId, ct);
                content = SerializeReport(dailyResult.Value!, format, "Daily Intake Vs Rejection Report");
                fileName = $"DailyIntakeVsRejectionReport_{timestamp}";
                break;

            default:
                return Result<ReportExportResult>.Failure($"Unsupported report type: {reportType}");
        }

        if (format == ExportFormat.Pdf)
        {
            fileName += ".pdf";
            contentType = "application/pdf";
        }
        else if (format == ExportFormat.Xml)
        {
            fileName += ".xml";
            contentType = "application/xml";
        }
        else
        {
            fileName += ".xlsx";
            contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        }

        return Result<ReportExportResult>.Success(new ReportExportResult
        {
            FileName = fileName,
            ContentType = contentType,
            FileContent = content
        });
    }

    /// <summary>
    /// Serializes report data to the requested format (CSV, Excel, or XML).
    /// </summary>
    private static byte[] SerializeReport<T>(IReadOnlyList<T> data, ExportFormat format, string reportTitle = "Report")
    {
        if (format == ExportFormat.Xml)
        {
            return SerializeReportToXml(data, reportTitle);
        }

        var properties = typeof(T).GetProperties();

        if (format == ExportFormat.Excel)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add(
                reportTitle.Length > 31 ? reportTitle[..31] : reportTitle);

            for (int c = 0; c < properties.Length; c++)
            {
                var cell = ws.Cell(1, c + 1);
                cell.Value = properties[c].Name;
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 58, 138);
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }
            ws.Row(1).Height = 24;

            for (int r = 0; r < data.Count; r++)
            {
                var item = data[r];
                int rowIdx = r + 2;
                for (int c = 0; c < properties.Length; c++)
                {
                    var val = properties[c].GetValue(item);
                    var cell = ws.Cell(rowIdx, c + 1);
                    if (val is DateTime dt)
                    {
                        cell.Value = dt.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
                    }
                    else if (val is DateTimeOffset dto)
                    {
                        cell.Value = dto.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        cell.Value = val?.ToString() ?? string.Empty;
                    }
                }
            }

            ws.Columns().AdjustToContents(12.0, 50.0);
            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return ms.ToArray();
        }

        var lines = new List<string>();

        // Header row
        lines.Add(string.Join(",", properties.Select(p => p.Name)));

        // Data rows
        foreach (var item in data)
        {
            var values = properties.Select(p =>
            {
                var val = p.GetValue(item);
                string formatted = val switch
                {
                    DateTime dt => dt.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
                    DateTimeOffset dto => dto.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
                    _ => val?.ToString() ?? string.Empty
                };
                return formatted.Replace(",", ";");
            });
            lines.Add(string.Join(",", values));
        }

        return System.Text.Encoding.UTF8.GetBytes(string.Join(Environment.NewLine, lines));
    }

    /// <inheritdoc/>
    public async Task<Result<ScannedByStatsReportResult>> GetScannedByStatsAsync(
        DateTime? fromDate, DateTime? toDate, string? searchText, DateTime? exactScanDate, int? createdBy = null,
        CancellationToken ct = default)
    {
        var result = await _documentIndexRepository.GetScannedByStatsAsync(
            fromDate, toDate, searchText, exactScanDate, createdBy, ct);
        return Result<ScannedByStatsReportResult>.Success(result);
    }

    /// <inheritdoc/>
    public async Task<byte[]> ExportScannedByStatsToExcelAsync(
        DateTime? fromDate, DateTime? toDate, string? searchText, DateTime? exactScanDate, int? createdBy = null,
        string? viewMode = null, CancellationToken ct = default)
    {
        var stats = await _documentIndexRepository.GetScannedByStatsAsync(
            fromDate, toDate, searchText, exactScanDate, createdBy, ct);

        using var workbook = new XLWorkbook();

        var includeByPerson = !string.Equals(viewMode, "by-date", StringComparison.OrdinalIgnoreCase);
        var includeByDate = !string.Equals(viewMode, "by-person", StringComparison.OrdinalIgnoreCase);

        if (includeByPerson)
        {
            var personRows = stats.ByScanner.Select((p, idx) => new object[]
            {
                idx + 1,
                p.ScanBy,
                p.ZoneName ?? "-",
                p.BlockName ?? "-",
                p.TotalFilesScanned,
                p.TotalPagesScanned,
                p.ActiveScanDays,
                p.FirstScanDate?.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) ?? "-",
                p.LastScanDate?.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) ?? "-"
            }).ToList();

            AddStyledWorksheet(
                workbook,
                "By Scanner Person",
                new[] { "S.No", "Scanned By", "Zone", "Block", "Total Files Scanned", "Total Pages Scanned", "Active Scan Days", "First Scan Date", "Last Scan Date" },
                personRows);
        }

        if (includeByDate)
        {
            var dateRows = stats.ByDateAndScanner.Select((d, idx) => new object[]
            {
                idx + 1,
                d.ScanDate?.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) ?? "-",
                d.ScanBy,
                d.ZoneName ?? "-",
                d.BlockName ?? "-",
                d.FilesScanned,
                d.PagesScanned
            }).ToList();

            AddStyledWorksheet(
                workbook,
                "Date-wise Scan Stats",
                new[] { "S.No", "Scan Date", "Scanned By", "Zone", "Block", "Files Scanned", "Pages Scanned" },
                dateRows);
        }

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    /// <inheritdoc/>
    public async Task<Result<ScannedFilesPagedResult>> GetScannedFileListAsync(
        string? scanBy, DateTime? scanDate, DateTime? fromDate, DateTime? toDate, string? searchText,
        int page, int pageSize, int? createdBy = null,
        CancellationToken ct = default)
    {
        var result = await _documentIndexRepository.GetScannedFileListAsync(
            scanBy, scanDate, fromDate, toDate, searchText, page, pageSize, createdBy, ct);
        return Result<ScannedFilesPagedResult>.Success(result);
    }

    /// <inheritdoc/>
    public async Task<byte[]> ExportScannedFilesToExcelAsync(
        string? scanBy, DateTime? scanDate, DateTime? fromDate, DateTime? toDate, string? searchText,
        int? createdBy = null,
        CancellationToken ct = default)
    {
        var result = await _documentIndexRepository.GetScannedFileListAsync(
            scanBy, scanDate, fromDate, toDate, searchText, page: 1, pageSize: 100000, createdBy, ct);

        using var workbook = new XLWorkbook();

        var rows = result.Items.Select((f, idx) => new object[]
        {
            idx + 1,
            f.FileNumber,
            f.FileName,
            f.PageCount,
            f.ScanBy ?? "Not Specified",
            f.ScanDate?.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) ?? "-",
            f.ZoneName ?? "-",
            f.WardName ?? "-",
            f.DepartmentName ?? "-",
            f.Year?.ToString() ?? "-"
        }).ToList();

        var sheetTitle = string.IsNullOrWhiteSpace(scanBy) ? "Scanned Files" : $"Files - {scanBy}";
        AddStyledWorksheet(
            workbook,
            sheetTitle,
            new[] { "S.No", "Index Number", "File Name", "Pages", "Scanned By", "Scanned Date", "Zone", "Block", "Department", "Year" },
            rows);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    private static void AddStyledWorksheet(
        XLWorkbook workbook,
        string sheetName,
        string[] headers,
        IReadOnlyList<object[]> rows)
    {
        var ws = workbook.Worksheets.Add(sheetName.Length > 31 ? sheetName[..31] : sheetName);
        ws.ShowGridLines = true;

        for (int c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 58, 138);
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }
        ws.Row(1).Height = 26;
        ws.SheetView.FreezeRows(1);

        for (int r = 0; r < rows.Count; r++)
        {
            var rowValues = rows[r];
            int rowIdx = r + 2;
            for (int c = 0; c < headers.Length; c++)
            {
                var cell = ws.Cell(rowIdx, c + 1);
                var val = rowValues[c];
                if (val is int intVal)
                    cell.Value = intVal;
                else
                    cell.Value = val?.ToString() ?? string.Empty;
            }
            if (r % 2 == 1)
            {
                ws.Range(rowIdx, 1, rowIdx, headers.Length).Style.Fill.BackgroundColor = XLColor.FromArgb(248, 250, 252);
            }
        }

        ws.Columns(1, headers.Length).AdjustToContents(12.0, 48.0);
    }

    /// <summary>
    /// Serializes report data to standard e-Governance portable XML structure.
    /// </summary>
    private static byte[] SerializeReportToXml<T>(IReadOnlyList<T> data, string reportTitle)
    {
        var properties = typeof(T).GetProperties();
        var root = new XElement("ReportExport",
            new XAttribute("generatedAt", DateTime.UtcNow.ToString("o")),
            new XAttribute("organization", "Nahar Developers"),
            new XAttribute("system", "Nahar Developers DMS"),
            new XAttribute("reportName", reportTitle),
            new XAttribute("totalRecords", data.Count),
            new XElement("Records",
                data.Select(item =>
                    new XElement("Record",
                        properties.Select(p =>
                        {
                            var val = p.GetValue(item);
                            return new XElement(p.Name, val?.ToString() ?? string.Empty);
                        })
                    )
                )
            )
        );

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root);
        using var ms = new MemoryStream();
        using (var writer = System.Xml.XmlWriter.Create(ms, new System.Xml.XmlWriterSettings { Indent = true, Encoding = System.Text.Encoding.UTF8 }))
        {
            doc.Save(writer);
        }
        return ms.ToArray();
    }
}
