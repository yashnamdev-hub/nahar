namespace MC.DMS.Domain.Interfaces;

public record CreateDocumentIndexCommand(
    string FileNumber,
    string FileName,
    int DepartmentId,
    int CreatedBy,
    int? CategoryId = null,
    int? SubCategoryId = null,
    int? Year = null,
    int? ZoneId = null,
    int? WardId = null,
    DateTimeOffset? DocReceivedDate = null,
    DateTimeOffset? DocReturnDate = null,
    string? ScanBy = null,
    DateTimeOffset? ScanDate = null
);

public record DocumentIndexResult(
    int DocIndexId,
    string FileNumber,
    string Message
);

public record DocumentIndexRecord(
    int DocIndexId,
    string FileNumber,
    string FileName,
    int Year,
    DateTimeOffset DocReceivedDate,
    DateTimeOffset? DocReturnDate,
    int DepartmentId,
    string? DepartmentName,
    int? CategoryId,
    string? CategoryName,
    bool IsActive,
    int CreatedBy,
    string? CreatedByName,
    DateTimeOffset CreatedDate,
    DateTimeOffset UpdatedDate,
    int TotalCount,
    bool HasDocument = false,
    int? ZoneId = null,
    string? ZoneName = null,
    int? WardId = null,
    string? WardName = null,
    string? ScanBy = null,
    DateTimeOffset? ScanDate = null,
    int? SubCategoryId = null,
    string? SubCategoryName = null
);

public record DocumentIndexKpiResult(
    int TotalIndexCount,
    int TodayIndexCount,
    int ReturnedCount,
    int PendingReturnCount,
    int MyTotalIndexCount = 0,
    int MyTodayIndexCount = 0,
    int MyReturnedCount = 0,
    int MyPendingReturnCount = 0
);

public record DocumentIndexSuggestionRecord(
    int DocIndexId,
    string FileNumber,
    string FileName,
    int Year,
    int DepartmentId,
    string? DepartmentName,
    int? CategoryId,
    string? CategoryName,
    DateTimeOffset DocReceivedDate
);

public record ScannedByPersonStatRecord(
    string ScanBy,
    int TotalFilesScanned,
    int TotalPagesScanned,
    int ActiveScanDays,
    DateTime? FirstScanDate,
    DateTime? LastScanDate,
    string? ZoneName = null,
    string? BlockName = null
);

public record ScannedByDateStatRecord(
    DateTime? ScanDate,
    string ScanBy,
    int FilesScanned,
    int PagesScanned,
    string? ZoneName = null,
    string? BlockName = null
);

public record ScannedByStatsReportResult(
    IReadOnlyList<ScannedByPersonStatRecord> ByScanner,
    IReadOnlyList<ScannedByDateStatRecord> ByDateAndScanner
);

public record ScannedFileRecord(
    int DocIndexId,
    string FileNumber,
    string FileName,
    int PageCount,
    string? ScanBy,
    DateTimeOffset? ScanDate,
    int? ZoneId,
    string? ZoneName,
    int? WardId,
    string? WardName,
    int? DepartmentId,
    string? DepartmentName,
    int? Year,
    bool HasDocument,
    int? DocumentId,
    int TotalCount,
    int TotalPages
);

public record ScannedFilesPagedResult(
    IReadOnlyList<ScannedFileRecord> Items,
    int TotalCount,
    int TotalPages,
    int Page,
    int PageSize
);

public interface IDocumentIndexRepository
{
    Task<DocumentIndexResult> InsertAsync(CreateDocumentIndexCommand command, CancellationToken ct = default);
    Task<(IReadOnlyList<DocumentIndexRecord> Records, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        string? searchText = null,
        int? departmentId = null,
        int? categoryId = null,
        int? year = null,
        bool? pendingUploadOnly = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int? createdBy = null,
        int? wardId = null,
        CancellationToken ct = default);
    Task<DocumentIndexKpiResult> GetKpisAsync(int? userId = null, CancellationToken ct = default);
    Task<bool> UpdateReturnDateAsync(int docIndexId, DateTimeOffset returnDate, int updatedBy, bool isSuperAdmin = false, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentIndexSuggestionRecord>> GetSuggestionsAsync(string? query, int top = 10, CancellationToken ct = default);
    Task<(bool Success, string Message)> DeleteAsync(int docIndexId, int deletedBy, bool isSuperAdmin = false, CancellationToken ct = default);
    Task<ScannedByStatsReportResult> GetScannedByStatsAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        string? searchText = null,
        DateTime? exactScanDate = null,
        int? createdBy = null,
        CancellationToken ct = default);
    Task<ScannedFilesPagedResult> GetScannedFileListAsync(
        string? scanBy,
        DateTime? scanDate,
        DateTime? fromDate,
        DateTime? toDate,
        string? searchText,
        int page,
        int pageSize,
        int? createdBy = null,
        CancellationToken ct = default);
}
