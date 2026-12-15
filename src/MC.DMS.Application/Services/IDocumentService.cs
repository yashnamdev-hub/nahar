using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for all document management operations.
/// </summary>
public interface IDocumentService
{
    /// <summary>Get a paged, role-scoped list of documents with optional filters.</summary>
    Task<Result<PagedResult<DocumentSummaryRecord>>> GetDocumentsAsync(
        PaginationParams pagination,
        int? categoryId, string? status, string? searchText, string? fileType,
        DateTime? fromDate, DateTime? toDate,
        int callerId, int? callerZoneId, int? callerDepartmentId,
        int? uploadedBy = null,
        CancellationToken ct = default);

    /// <summary>Get a single document by ID with zone/department authorization check.</summary>
    Task<Result<DocumentRecord>> GetDocumentByIdAsync(
        int documentId, int callerId, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default);

    /// <summary>Get decrypted document file stream for viewing or downloading with zone/department authorization check.</summary>
    Task<Result<DocumentDownloadResult>> GetDocumentFileAsync(
        int documentId, int callerId, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default);

    /// <summary>Get dashboard statistics, using Redis cache (5-min TTL).</summary>
    Task<Result<DashboardStatsRecord>> GetDashboardStatsAsync(
        int? userId = null, DateTime? fromDate = null, DateTime? toDate = null,
        CancellationToken ct = default);

    /// <summary>Upload a new document: validate, encrypt, store in MinIO, persist metadata.</summary>
    Task<Result<int>> UploadDocumentAsync(UploadDocumentCommand command, CancellationToken ct = default);

    /// <summary>Find an active digital document linked to a physical DocumentIndex ID.</summary>
    Task<Result<DocumentRecord?>> GetDocumentByIndexIdAsync(
        int docIndexId, int userId, int? zoneId, int? departmentId, CancellationToken ct = default);

    /// <summary>Replace existing document file with a new version (Version N+1), preserving metadata and history.</summary>
    Task<Result<int>> ReplaceDocumentAsync(
        int docIndexId, UploadDocumentCommand command, string? changeNotes, CancellationToken ct = default);

    /// <summary>Upload multiple documents in a single operation, isolating failures per file.</summary>
    Task<Result<BulkUploadResponseDto>> BulkUploadDocumentsAsync(
        IReadOnlyList<UploadDocumentCommand> commands,
        CancellationToken ct = default);

    /// <summary>Update document metadata (title, category, description, tags) and increment version.</summary>
    Task<Result> UpdateDocumentAsync(
        int documentId, string title, string? titlePa, string? description,
        int? categoryId, string[]? tags, int updatedByUserId,
        CancellationToken ct = default);

    /// <summary>Submits an uploaded document with completed metadata to the Agency Checker QC queue.</summary>
    Task<Result> SubmitToQcAsync(int documentId, int userId, CancellationToken ct = default);

    /// <summary>Soft-delete a document (move to trash).</summary>
    Task<Result> DeleteDocumentAsync(int documentId, int deletedByUserId, CancellationToken ct = default);

    /// <summary>Restore a soft-deleted document from trash.</summary>
    Task<Result> RestoreDocumentAsync(int documentId, CancellationToken ct = default);

    /// <summary>Permanently delete a document after OTP verification. Removes from storage and DB.</summary>
    Task<Result> PermanentDeleteAsync(int documentId, int deletedByUserId, string otpCode, CancellationToken ct = default);

    /// <summary>Create a share link with audience limits, view-only controls, and authentication options.</summary>
    Task<Result<ShareDocumentResult>> ShareDocumentAsync(
        int documentId, int sharedByUserId, bool isRedacted,
        string? passcode, int expirationDays, int? maxViews,
        string targetAudienceType = "ANYONE_WITH_PASSCODE",
        int[]? allowedUserIds = null,
        int[]? allowedRoleIds = null,
        string? recipientPhone = null,
        string? recipientEmail = null,
        bool requireAuth = true,
        bool requireOtp = false,
        bool allowDownload = false,
        bool allowPrint = false,
        CancellationToken ct = default);

    /// <summary>Access a shared document by token, validating audience, passcode/OTP, and view limits.</summary>
    Task<Result<SharedDocumentAccessResult>> AccessSharedDocumentAsync(
        string accessToken, string? passcode, string? otpCode,
        int? callerUserId = null, int? callerRoleId = null,
        CancellationToken ct = default);

    /// <summary>Get decrypted file stream for a shared document, checking audience and view-only permissions.</summary>
    Task<Result<DocumentDownloadResult>> GetSharedDocumentFileAsync(
        string accessToken, string? passcode, string? otpCode,
        int? callerUserId = null, int? callerRoleId = null,
        bool isDownloadAttempt = false,
        CancellationToken ct = default);

    /// <summary>Send OTP to the registered recipient phone for a shared link.</summary>
    Task<Result> SendShareLinkOtpAsync(string accessToken, CancellationToken ct = default);

    /// <summary>Get a paged list of soft-deleted documents (trash).</summary>
    Task<Result<PagedResult<TrashDocumentRecord>>> GetTrashAsync(
        PaginationParams pagination, int callerId, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default);

    /// <summary>Get version history for a document with authorization check.</summary>
    Task<Result<IReadOnlyList<DocumentVersionRecord>>> GetDocumentVersionsAsync(
        int documentId, int callerId, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default);

    /// <summary>Merge multiple documents into a single PDF and upload to storage.</summary>
    Task<Result<MergeFilesResult>> MergeFilesAsync(
        int[] documentIds, int requestedByUserId, string? outputTitle,
        CancellationToken ct = default);
}
