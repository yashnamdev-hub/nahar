using System.Text.Json;
using ClosedXML.Excel;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Extensions.Logging;

namespace MC.DMS.Application.Services;

/// <summary>
/// Service for recording and querying document-level audit events and compliance reports.
/// </summary>
public sealed class DocumentAuditService : IDocumentAuditService
{
    private readonly IDocumentAuditRepository _auditRepository;
    private readonly ILogger<DocumentAuditService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public DocumentAuditService(
        IDocumentAuditRepository auditRepository,
        ILogger<DocumentAuditService> logger)
    {
        _auditRepository = auditRepository;
        _logger = logger;
    }

    public async Task LogActionAsync(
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
        CancellationToken ct = default)
    {
        try
        {
            var oldJson = oldValues is null ? null : (oldValues is string s1 ? s1 : JsonSerializer.Serialize(oldValues, JsonOptions));
            var newJson = newValues is null ? null : (newValues is string s2 ? s2 : JsonSerializer.Serialize(newValues, JsonOptions));

            // Derive location/network if not explicitly supplied
            var resolvedLocation = !string.IsNullOrWhiteSpace(locationOrBranch)
                ? locationOrBranch
                : ResolveAccessLocation(ipAddress);

            await _auditRepository.InsertAsync(
                documentId: documentId,
                documentNumber: documentNumber,
                userId: userId,
                userName: userName,
                userRole: userRole,
                zoneName: zoneName,
                departmentName: departmentName,
                actionType: actionType,
                actionDescription: actionDescription,
                oldValues: oldJson,
                newValues: newJson,
                ipAddress: string.IsNullOrWhiteSpace(ipAddress) ? "0.0.0.0" : ipAddress,
                userAgent: userAgent,
                locationOrBranch: resolvedLocation,
                accessChannel: accessChannel,
                ct: ct);
        }
        catch (Exception ex)
        {
            // Audit persistence failure should never abort the primary business operation
            _logger.LogError(ex, "Failed to log document audit trail for DocumentId {DocumentId}, Action {Action}",
                documentId, actionType);
        }
    }

    public async Task<PagedResult<DocumentAuditRecord>> GetDocumentTimelineAsync(
        int documentId,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        return await _auditRepository.GetByDocumentAsync(
            documentId,
            new PaginationParams(page, pageSize),
            ct);
    }

    public async Task<PagedResult<DocumentAuditRecord>> GetComplianceAuditLogAsync(
        DateTime? fromDate,
        DateTime? toDate,
        int? userId,
        string? actionType,
        string? zoneName,
        string? departmentName,
        string? searchTerm,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        if (toDate.HasValue && toDate.Value.TimeOfDay == TimeSpan.Zero)
        {
            toDate = toDate.Value.Date.AddDays(1).AddTicks(-1);
        }

        return await _auditRepository.GetPagedAsync(
            fromDate,
            toDate,
            userId,
            actionType,
            zoneName,
            departmentName,
            searchTerm,
            new PaginationParams(page, pageSize),
            ct);
    }

    public async Task<byte[]> ExportComplianceAuditLogToExcelAsync(
        DateTime? fromDate,
        DateTime? toDate,
        int? userId,
        string? actionType,
        string? zoneName,
        string? departmentName,
        string? searchTerm,
        CancellationToken ct = default)
    {
        if (toDate.HasValue && toDate.Value.TimeOfDay == TimeSpan.Zero)
        {
            toDate = toDate.Value.Date.AddDays(1).AddTicks(-1);
        }

        // Pull up to 10,000 records for the export
        var pagedResult = await _auditRepository.GetPagedAsync(
            fromDate,
            toDate,
            userId,
            actionType,
            zoneName,
            departmentName,
            searchTerm,
            new PaginationParams(1, 10000),
            ct);

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Document Audit Trail");

        // Title Block
        worksheet.Cell(1, 1).Value = "Nahar Developers - Document Audit & Compliance Report";
        worksheet.Range(1, 1, 1, 12).Merge();
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 14;
        worksheet.Cell(1, 1).Style.Font.FontColor = XLColor.White;
        worksheet.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A8A"); // Navy
        worksheet.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        worksheet.Cell(2, 1).Value = $"Generated on: {DateTime.Now:dd-MM-yyyy HH:mm:ss} IST | Records: {pagedResult.Items.Count}";
        worksheet.Range(2, 1, 2, 12).Merge();
        worksheet.Cell(2, 1).Style.Font.Italic = true;
        worksheet.Cell(2, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");

        // Table Headers
        string[] headers =
        [
            "Audit ID",
            "Date & Time (IST)",
            "Doc ID",
            "Document / Deed No",
            "Action",
            "Description",
            "User Name",
            "Role",
            "Zone",
            "Department",
            "IP Address",
            "Location / Network"
        ];

        int headerRow = 4;
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = worksheet.Cell(headerRow, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#2563EB"); // Royal Blue
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // Data Rows
        int currentRow = headerRow + 1;
        foreach (var item in pagedResult.Items)
        {
            worksheet.Cell(currentRow, 1).SetValue(item.AuditTrailId);
            worksheet.Cell(currentRow, 2).SetValue(item.CreatedAt.ToString("dd-MM-yyyy HH:mm:ss"));
            worksheet.Cell(currentRow, 3).SetValue(item.DocumentId);
            worksheet.Cell(currentRow, 4).SetValue(item.DocumentNumber ?? "-");
            worksheet.Cell(currentRow, 5).SetValue(item.ActionType);
            worksheet.Cell(currentRow, 6).SetValue(item.ActionDescription);
            worksheet.Cell(currentRow, 7).SetValue(item.UserName ?? "External / System");
            worksheet.Cell(currentRow, 8).SetValue(item.UserRole ?? "-");
            worksheet.Cell(currentRow, 9).SetValue(item.ZoneName ?? "-");
            worksheet.Cell(currentRow, 10).SetValue(item.DepartmentName ?? "-");
            worksheet.Cell(currentRow, 11).SetValue(item.IpAddress);
            worksheet.Cell(currentRow, 12).SetValue(item.LocationOrBranch ?? "Unknown");

            // Zebra striping
            if (currentRow % 2 == 0)
            {
                worksheet.Range(currentRow, 1, currentRow, 12).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
            }

            currentRow++;
        }

        worksheet.Columns().AdjustToContents();

        using var memoryStream = new MemoryStream();
        workbook.SaveAs(memoryStream);
        return memoryStream.ToArray();
    }

    /// <summary>
    /// Resolves access location combining GPS coordinates (if provided by client HTML5 Geolocation)
    /// and client network IP address. Detects Ludhiana municipal boundary (~30.70 to 31.15 N, 75.60 to 76.15 E).
    /// </summary>
    public static string ResolveAccessLocation(string ipAddress, double? lat = null, double? lon = null, double? accuracy = null)
    {
        if (lat.HasValue && lon.HasValue && Math.Abs(lat.Value) > 0.0001 && Math.Abs(lon.Value) > 0.0001)
        {
            var isLudhiana = lat.Value >= 30.70 && lat.Value <= 31.15 &&
                             lon.Value >= 75.60 && lon.Value <= 76.15;

            var region = isLudhiana ? "Ludhiana Municipal Limits" : "Remote / Field Access";
            var accStr = accuracy.HasValue && accuracy.Value > 0 ? $" ±{accuracy.Value:F0}m" : "";
            return $"{region} ({lat.Value:F4}° N, {lon.Value:F4}° E{accStr})";
        }

        if (string.IsNullOrWhiteSpace(ipAddress))
            return "Unknown Location";

        if (ipAddress == "::1" || ipAddress == "127.0.0.1")
            return "Local Server / Loopback";

        if (ipAddress.StartsWith("10.") || ipAddress.StartsWith("192.168.") || ipAddress.StartsWith("172.16."))
            return "Nahar Corporate Intranet (Office Wi-Fi)";

        return $"External Network ({ipAddress})";
    }
}
