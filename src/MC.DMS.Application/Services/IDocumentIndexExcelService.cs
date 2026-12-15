using MC.DMS.Domain.Interfaces;

namespace MC.DMS.Application.Services;

public record DocumentIndexBulkImportRowError(
    int RowNumber,
    string FileNumber,
    string ErrorMessage
);

public record DocumentIndexBulkImportResult(
    int TotalRows,
    int SuccessCount,
    int FailureCount,
    int SkippedCount,
    IReadOnlyList<DocumentIndexBulkImportRowError> Errors,
    IReadOnlyList<DocumentIndexResult> ImportedRecords,
    string? UpdatedExcelBase64 = null,
    string? UpdatedExcelFileName = null
);

public record BulkManifestItemDto(
    string FileNumber,
    string? FileName,
    int? DocIndexId,
    int? DepartmentId,
    string? DepartmentName,
    int? CategoryId,
    string? CategoryName,
    int? Year,
    bool IsValidIndex,
    bool HasExistingDocument,
    int? ExistingDocId,
    string? StatusMessage,
    bool IsAlreadyUploaded = false,
    string? PreviousStatus = null
);

public record BulkManifestUploadStatusItem(
    string FileNumber,
    string? FileName,
    string? DepartmentName,
    string? CategoryName,
    int? Year,
    string Status,
    int? DocumentId = null
);

public interface IDocumentIndexExcelService
{
    /// <summary>
    /// Generates a standardized Excel (.xlsx) template for Document Indexing with pre-configured columns,
    /// validation guidelines, sample rows, and an auto-populated Master Reference lookup sheet.
    /// </summary>
    Task<byte[]> GenerateTemplateAsync(CancellationToken ct = default);

    /// <summary>
    /// Parses and validates an uploaded Excel file, resolving entity names (Zones, Blocks, Departments, Categories)
    /// to their system IDs, verifying uniqueness, date constraints, and creating valid document index records.
    /// Automatically detects single 'Status' column, skips previously successful rows (SUCCESS/SKIPPED),
    /// updates status directly in the Excel file, and returns the updated Excel for auto-download.
    /// </summary>
    Task<DocumentIndexBulkImportResult> ImportExcelAsync(Stream stream, int createdByUserId, CancellationToken ct = default);

    /// <summary>
    /// Exports filtered DocumentIndex records to a formatted Excel (.xlsx) workbook with strict DD-MM-YYYY date formatting.
    /// When <paramref name="simpleScannedByOnly"/> is true, exports a minimal 4-column Scanned By report (S.No, File Number, Scanned By, Scan Date).
    /// </summary>
    Task<byte[]> ExportRegistryExcelAsync(
        string? searchText = null,
        int? departmentId = null,
        int? categoryId = null,
        int? year = null,
        bool? pendingUploadOnly = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int? createdBy = null,
        int? wardId = null,
        bool simpleScannedByOnly = false,
        CancellationToken ct = default);

    /// <summary>
    /// Parses an Excel manifest sheet (.xlsx or .xls) uploaded by a Maker, extracting candidate file numbers,
    /// verifying them against the physical DocumentIndex registry, and returning reconciliation status.
    /// Detects existing 'Status' column to flag already-uploaded records as SKIPPED.
    /// </summary>
    Task<IReadOnlyList<BulkManifestItemDto>> ParseUploadManifestAsync(Stream stream, CancellationToken ct = default);

    /// <summary>
    /// Validates a list of candidate file numbers against the physical DocumentIndex registry.
    /// </summary>
    Task<IReadOnlyList<BulkManifestItemDto>> ValidateFileNumbersAsync(IReadOnlyList<string> fileNumbers, CancellationToken ct = default);

    /// <summary>
    /// Generates an updated Excel (.xlsx) file reflecting the final upload status of each file in a batch.
    /// Contains a single 'Status' column (SUCCESS, SKIPPED, or FAILED: <reason>) for seamless re-upload.
    /// </summary>
    Task<byte[]> GenerateUploadStatusExcelAsync(IReadOnlyList<BulkManifestUploadStatusItem> items, CancellationToken ct = default);
}
