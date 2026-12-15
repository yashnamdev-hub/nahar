using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for document CRUD and query operations.
/// </summary>
public interface IDocumentRepository
{
    Task<DocumentRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<PagedResult<DocumentSummaryRecord>> GetPagedAsync(
        DocumentFilterParams filter,
        PaginationParams pagination,
        int? scopedZoneId = null,
        int? scopedDepartmentId = null,
        CancellationToken ct = default);

    Task<int> CreateAsync(DocumentRecord document, CancellationToken ct = default);

    Task<bool> UpdateAsync(DocumentRecord document, CancellationToken ct = default);

    Task SoftDeleteAsync(int documentId, int deletedByUserId, CancellationToken ct = default);

    Task<bool> RestoreAsync(int documentId, CancellationToken ct = default);

    Task<bool> PermanentDeleteAsync(int documentId, CancellationToken ct = default);

    Task<PagedResult<TrashDocumentRecord>> GetTrashAsync(
        PaginationParams pagination,
        int? scopedZoneId = null,
        int? scopedDepartmentId = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<DocumentVersionRecord>> GetVersionsAsync(int documentId, CancellationToken ct = default);

    Task<DocumentRecord?> GetByIndexIdAsync(int docIndexId, CancellationToken ct = default);

    Task<int> ReplaceDocumentAsync(int documentId, DocumentRecord newVersion, string? changeNotes, CancellationToken ct = default);

    Task<DashboardStatsRecord> GetDashboardStatsAsync(
        int? userId = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        CancellationToken ct = default);

    Task<PagedResult<AgencyCheckerItemRecord>> GetAgencyCheckerAvailableQueuePagedAsync(
        PaginationParams pagination, int? departmentId = null, string? searchText = null, CancellationToken ct = default);

    Task<PagedResult<AgencyCheckerItemRecord>> GetAgencyCheckerMyBucketPagedAsync(
        int checkerUserId, PaginationParams pagination, string? searchText = null, CancellationToken ct = default);

    Task<bool> ClaimDocumentForAgencyCheckerAsync(int documentId, int checkerUserId, CancellationToken ct = default);

    Task ReviewDocumentByAgencyCheckerAsync(
        int documentId, int checkerUserId, string decision,
        bool isLegible, bool isPageCountMatched, bool isMarginAligned, bool isComplete,
        string? rejectionCategory, string? remarks, CancellationToken ct = default);

    Task<AgencyCheckerMetricsRecord> GetAgencyCheckerMetricsAsync(int checkerUserId, DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default);

    Task<MakerMetricsRecord> GetMakerMetricsAsync(int makerUserId, DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default);

    Task<IReadOnlyList<AdminUserProductivityRecord>> GetAdminUserProductivityReportAsync(
        DateTime? fromDate, DateTime? toDate, int? userId, int? roleId, int? departmentId, int? zoneId, bool? isActive, string? searchText,
        CancellationToken ct = default);

    Task<IReadOnlyList<DepartmentProgressRecord>> GetDepartmentProgressReportAsync(
        DateTime? fromDate, DateTime? toDate, int? zoneId,
        CancellationToken ct = default);

    Task<IReadOnlyList<DailyIntakeVsRejectionRecord>> GetDailyIntakeVsRejectionReportAsync(
        DateTime? fromDate, DateTime? toDate, int? departmentId, int? zoneId,
        CancellationToken ct = default);

    Task<bool> SubmitToQcAsync(int documentId, int userId, CancellationToken ct = default);

    Task<PagedResult<AgencyCheckerItemRecord>> GetDeptAdminPendingQueuePagedAsync(
        PaginationParams pagination, int? departmentId, string? searchText,
        int? zoneId = null, int? categoryId = null, int? wardId = null, bool onlyUnmappedBlock = false, int? adminUserId = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<DepartmentCheckerRecord>> GetDepartmentCheckersAsync(
        int? departmentId, int? zoneId = null, int? adminUserId = null, CancellationToken ct = default);

    Task<IReadOnlyList<ZoneBlockAssignmentRecord>> GetZoneBlocksWithAssignmentsAsync(
        int? zoneId = null, int? adminUserId = null, CancellationToken ct = default);

    Task<int> AssignBlocksToCheckerAsync(
        int checkerUserId, IReadOnlyList<int> wardIds, int adminUserId, int? zoneId = null, bool replaceCheckerBlocks = true, CancellationToken ct = default);

    Task<bool> UnassignBlockAsync(
        int wardId, int adminUserId, int? zoneId = null, CancellationToken ct = default);

    Task<bool> BackfillDocumentBlockAsync(
        int documentId, int zoneId, int wardId, int adminUserId, int? adminZoneId = null, CancellationToken ct = default);

    Task<bool> AssignDeptCheckerAsync(
        int documentId, int deptCheckerUserId, int adminUserId, string? remarks, CancellationToken ct = default);

    Task<PagedResult<AgencyCheckerItemRecord>> GetDeptCheckerMyQueuePagedAsync(
        int checkerUserId, PaginationParams pagination, string? searchText = null,
        int? departmentId = null, int? categoryId = null, int? wardId = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<CheckerAssignedBlockRecord>> GetDeptCheckerAssignedBlocksAsync(
        int checkerUserId, CancellationToken ct = default);

    Task<bool> ReviewDeptCheckerDocumentAsync(
        int documentId, int checkerUserId, string action, string? remarks = null, CancellationToken ct = default);

    Task<(int ZoneId, int? WardId)?> GetIndexMetadataByFileNumberAsync(
        string fileNumber, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentFolderMigrationItem>> GetDocumentsForFolderMigrationAsync(
        CancellationToken ct = default);

    Task<bool> UpdateStoragePathAsync(
        int documentId, string newStorageKey, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentVersionMigrationItem>> GetDocumentVersionsForMigrationAsync(
        CancellationToken ct = default);

    Task<bool> UpdateVersionStoragePathAsync(
        int versionId, string newStorageKey, CancellationToken ct = default);
}

/// <summary>
/// Document projection used by the Zone/Block/Date folder segregation migration.
/// </summary>
public sealed record DocumentFolderMigrationItem
{
    public int Id { get; init; }
    public string StorageKey { get; init; } = string.Empty;
    public string? FilePath { get; init; }
    public int ZoneId { get; init; }
    public int? BlockId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string ZoneName { get; init; } = "Unzoned";
    public string BlockName { get; init; } = "Unblocked";
}

/// <summary>
/// Historical document version projection used by folder segregation migration.
/// </summary>
public sealed record DocumentVersionMigrationItem
{
    public int VersionId { get; init; }
    public int DocumentId { get; init; }
    public string StorageKey { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
    public string ZoneName { get; init; } = "Unzoned";
    public string BlockName { get; init; } = "Unblocked";
}

public sealed record DepartmentCheckerRecord(
    int Id,
    string FullName,
    string Email,
    string RoleName,
    string? DepartmentName,
    int? ZoneId = null,
    string? ZoneName = null,
    int AssignedBlockCount = 0,
    string? AssignedBlockNames = null);

public sealed record ZoneBlockAssignmentRecord(
    int WardId,
    string WardName,
    int WardNumber,
    int ZoneId,
    string ZoneName,
    int? AssignedCheckerId,
    string? AssignedCheckerName,
    string? AssignedCheckerEmail,
    DateTimeOffset? AssignedAt,
    int PendingDocumentCount);

public sealed record CheckerAssignedBlockRecord(
    int WardId,
    string WardName,
    int WardNumber,
    int ZoneId,
    string ZoneName,
    DateTimeOffset AssignedAt,
    int PendingDocumentCount);

/// <summary>
/// Projection record for Maker Category Distribution.
/// </summary>
public sealed record MakerCategoryDistributionRecord(string CategoryName, int DocumentCount);

/// <summary>
/// KPI metrics for Maker / Operator Dashboard.
/// </summary>
public sealed record MakerMetricsRecord
{
    public int MyTotalUploaded { get; init; }
    public int UploadedByMeToday { get; init; }
    public int MyTotalPages { get; init; }
    public int MyPagesToday { get; init; }
    public int TotalUploadedAllMakers { get; init; }
    public int TotalPagesAllMakers { get; init; }
    public int PendingAtChecker { get; init; }
    public int PendingPagesAtChecker { get; init; }
    public int ApprovedCount { get; init; }
    public int ApprovedPages { get; init; }
    public int RejectedCount { get; init; }
    public int RejectedPages { get; init; }
    public IReadOnlyList<MakerCategoryDistributionRecord> CategoryDistribution { get; init; } = Array.Empty<MakerCategoryDistributionRecord>();
}

/// <summary>
/// Filter parameters for document queries.
/// </summary>
public sealed record DocumentFilterParams
{
    public int? CategoryId { get; init; }
    public string? Status { get; init; }
    public string? SearchText { get; init; }
    public int? ZoneId { get; init; }
    public int? DepartmentId { get; init; }
    public string? FileType { get; init; }
    public DateTime? FromDate { get; init; }
    public DateTime? ToDate { get; init; }
    public int? UploadedBy { get; init; }
}

/// <summary>
/// Lightweight document record returned from the repository layer.
/// </summary>
public sealed record DocumentRecord
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? TitlePa { get; init; }
    public string Filename { get; init; } = string.Empty;
    public string FileExtension { get; init; } = string.Empty;
    public long FileSizeBytes { get; init; }
    public string MimeType { get; init; } = string.Empty;
    public string StorageKey { get; init; } = string.Empty;
    public string EncryptionKeyId { get; init; } = string.Empty;
    public string? FileHash { get; init; }
    public int? TotalPages { get; init; }
    public int? ProcessedPages { get; init; }
    public string? FileNumber { get; init; }
    public int? DocIndexId { get; init; }
    public string? DigitizationStatus { get; init; }
    public int? CategoryId { get; init; }
    public int DepartmentId { get; init; }
    public int ZoneId { get; init; }
    public int? WardId { get; init; }
    public int UploadedBy { get; init; }
    public int? AssignedCheckerId { get; init; }
    public string? Description { get; init; }
    public string? ExtractedText { get; init; }
    public string? OcrLanguage { get; init; }
    public decimal? OcrConfidence { get; init; }
    public string? AiClassification { get; init; }
    public decimal? AiConfidence { get; init; }
    public string Status { get; init; } = string.Empty;
    public bool IsDeleted { get; init; }
    public DateTime? DeletedAt { get; init; }
    public int? DeletedBy { get; init; }
    public DateTime? RetentionExpiresAt { get; init; }
    public int Version { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>
/// Summary projection for paged document listings.
/// </summary>
public sealed record DocumentSummaryRecord
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Filename { get; init; } = string.Empty;
    public string? FileNumber { get; init; }
    public string? DigitizationStatus { get; init; }
    public string? CategoryName { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public string? UploaderName { get; init; }
    public int? UploadedBy { get; init; }
    public long FileSizeBytes { get; init; }
    public string? FileExtension { get; init; }
    public int? TotalPages { get; init; }
    public int? ProcessedPages { get; init; }
}

/// <summary>
/// Projection for trash listing — includes deletion metadata.
/// </summary>
public sealed record TrashDocumentRecord
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Filename { get; init; } = string.Empty;
    public string? CategoryName { get; init; }
    public DateTime? DeletedAt { get; init; }
    public string? DeletedByName { get; init; }
    public DateTime? RetentionExpiresAt { get; init; }
}

/// <summary>
/// Version history record for a document.
/// </summary>
public sealed record DocumentVersionRecord
{
    public int Id { get; init; }
    public int VersionNumber { get; init; }
    public long FileSizeBytes { get; init; }
    public string? ChangeNotes { get; init; }
    public string? UploadedByName { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>
/// Dashboard statistics returned by sp_dashboard_statistics.
/// </summary>
public sealed record DashboardStatsRecord
{
    public long TotalDocuments { get; init; }
    public decimal StorageUsedBytes { get; init; }
    public long ActiveDocuments { get; init; }
    public long DeedRegister { get; init; }
    public long Categories { get; init; }
    public long PresentToday { get; init; }
    public System.Text.Json.JsonElement? StatusWiseDocuments { get; init; }
    public System.Text.Json.JsonElement? FileTypeWiseCount { get; init; }
    public System.Text.Json.JsonElement? FileTypeWiseSize { get; init; }
    public System.Text.Json.JsonElement? MonthWiseUploads { get; init; }
    public System.Text.Json.JsonElement? UploadsByStaff { get; init; }
}

/// <summary>
/// Projection record for Agency Checker Queue and Bucket items.
/// </summary>
public sealed record AgencyCheckerItemRecord
{
    public int DocumentId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Filename { get; init; } = string.Empty;
    public long FileSizeBytes { get; init; }
    public string MimeType { get; init; } = string.Empty;
    public string StoragePath { get; init; } = string.Empty;
    public int? BatchId { get; init; }
    public string? BatchNumber { get; init; }
    public string? FileNumber { get; init; }
    public int DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public int? CategoryId { get; init; }
    public string? CategoryName { get; init; }
    public int? ZoneId { get; init; }
    public string? ZoneName { get; init; }
    public int? WardId { get; init; }
    public string? BlockName { get; init; }
    public string? AssignedCheckerName { get; init; }
    public int ExpectedPageCount { get; init; }
    public int ScannedPageCount { get; init; }
    public string DigitizationStatus { get; init; } = string.Empty;
    public int? AssignedCheckerId { get; init; }
    public DateTime? ClaimedAt { get; init; }
    public int ScannedByUserId { get; init; }
    public string? ScannedByUserName { get; init; }
    public DateTime ScannedAt { get; init; }
    public DateTime? QcSubmittedAt { get; init; }
    public DateTime? QcSlaDeadline { get; init; }
    public decimal AgingHours { get; init; }
    public bool IsSlaBreached { get; init; }
}

/// <summary>
/// KPI metrics for Agency Checker Dashboard.
/// </summary>
public sealed record AgencyCheckerMetricsRecord
{
    public int AvailableQueueCount { get; init; }
    public int AvailableQueuePages { get; init; }
    public int MyBucketCount { get; init; }
    public int MyBucketPages { get; init; }
    public int ApprovedTodayCount { get; init; }
    public int ApprovedTodayPages { get; init; }
    public int RejectedTodayCount { get; init; }
    public int RejectedTodayPages { get; init; }
}

/// <summary>
/// Represents an admin-facing user productivity audit record including contact info, role, and pages processed.
/// </summary>
public sealed record AdminUserProductivityRecord
{
    public int UserId { get; init; }
    public string Username { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? WhatsappNumber { get; init; }
    public string? Email { get; init; }
    public int RoleId { get; init; }
    public string RoleName { get; init; } = string.Empty;
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public int? ZoneId { get; init; }
    public string? ZoneName { get; init; }
    public bool IsActive { get; init; }
    public bool IsLocked { get; init; }
    public DateTime? LastLoginAt { get; init; }

    public int UploadedFilesCount { get; init; }
    public int TotalScannedPages { get; init; }
    public int PagesToday { get; init; }
    public int ApprovedFilesCount { get; init; }
    public int ApprovedPages { get; init; }
    public int RejectedFilesCount { get; init; }
    public int RejectedPages { get; init; }
    public int PendingFilesCount { get; init; }
    public int PendingPages { get; init; }
    public int CheckerReviewedFiles { get; init; }
    public int CheckerReviewedPages { get; init; }
}

/// <summary>
/// Represents progress and digitisation metrics grouped by municipal department.
/// </summary>
public sealed record DepartmentProgressRecord
{
    public int DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public string? ZoneName { get; init; }
    public int TotalFiles { get; init; }
    public int TotalPages { get; init; }
    public int ApprovedFiles { get; init; }
    public int ApprovedPages { get; init; }
    public int RejectedFiles { get; init; }
    public int RejectedPages { get; init; }
    public int PendingFiles { get; init; }
    public int PendingPages { get; init; }
    public int ActiveMakers { get; init; }
    public int ActiveCheckers { get; init; }
    public decimal CompletionRate { get; init; }
}

/// <summary>
/// Represents daily intake volume, approval, rejection, and rejection rate trends.
/// </summary>
public sealed record DailyIntakeVsRejectionRecord
{
    public DateTime Date { get; init; }
    public int IntakeFiles { get; init; }
    public int IntakePages { get; init; }
    public int ApprovedFiles { get; init; }
    public int ApprovedPages { get; init; }
    public int RejectedFiles { get; init; }
    public int RejectedPages { get; init; }
    public int PendingFiles { get; init; }
    public int PendingPages { get; init; }
    public decimal RejectionRate { get; init; }
}

