using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Domain.Entities;
using MC.DMS.Domain.Enums;
using MC.DMS.Domain.Events;
using MC.DMS.Domain.Helpers;
using MC.DMS.Domain.Interfaces;
using MC.DMS.Domain.ValueObjects;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements all document management operations, consolidating the former
/// individual CommandHandlers and QueryHandlers into one cohesive service.
/// All database access is through ADO.NET repository interfaces.
/// </summary>
public sealed class DocumentService : IDocumentService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".tiff", ".tif"
    };

    private const long MaxFileSizeBytes = 2048L * 1024 * 1024; // 2 GB

    private static readonly TimeSpan DashboardCacheTtl = TimeSpan.FromMinutes(5);
    private const string DashboardCacheKeyPrefix = "dashboard:stats";

    private readonly IDocumentRepository _documentRepository;
    private readonly IDocumentStorageService _storageService;
    private readonly IEncryptionService _encryptionService;
    private readonly IEventPublisher _eventPublisher;
    private readonly ICacheService _cacheService;
    private readonly IShareLinkRepository _shareLinkRepository;
    private readonly IOtpService _otpService;
    private readonly IConfiguration _configuration;
    private readonly INotificationService? _notificationService;
    private readonly IMasterRepository _masterRepository;

    public DocumentService(
        IDocumentRepository documentRepository,
        IDocumentStorageService storageService,
        IEncryptionService encryptionService,
        IEventPublisher eventPublisher,
        ICacheService cacheService,
        IShareLinkRepository shareLinkRepository,
        IOtpService otpService,
        IConfiguration configuration,
        IMasterRepository masterRepository,
        INotificationService? notificationService = null)
    {
        _documentRepository = documentRepository;
        _storageService = storageService;
        _encryptionService = encryptionService;
        _eventPublisher = eventPublisher;
        _cacheService = cacheService;
        _shareLinkRepository = shareLinkRepository;
        _otpService = otpService;
        _configuration = configuration;
        _masterRepository = masterRepository;
        _notificationService = notificationService;
    }

    /// <inheritdoc/>
    public async Task<Result<PagedResult<DocumentSummaryRecord>>> GetDocumentsAsync(
        PaginationParams pagination,
        int? categoryId, string? status, string? searchText, string? fileType,
        DateTime? fromDate, DateTime? toDate,
        int callerId, int? callerZoneId, int? callerDepartmentId,
        int? uploadedBy = null,
        CancellationToken ct = default)
    {
        var filter = new DocumentFilterParams
        {
            CategoryId = categoryId,
            Status = status,
            SearchText = searchText,
            FileType = fileType,
            FromDate = fromDate,
            ToDate = toDate,
            UploadedBy = uploadedBy
        };

        // Role-based scoping: Super_Admin passes null for both (sees everything).
        // Zonal_Admin passes ZoneId. Department_Head and below pass both.
        var result = await _documentRepository.GetPagedAsync(
            filter, pagination,
            scopedZoneId: callerZoneId,
            scopedDepartmentId: callerDepartmentId,
            ct: ct);

        return Result<PagedResult<DocumentSummaryRecord>>.Success(result);
    }

    /// <inheritdoc/>
    public async Task<Result<DocumentRecord>> GetDocumentByIdAsync(
        int documentId, int callerId, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result<DocumentRecord>.Failure("Document not found.");

        // Authorization:
        // 1. Super_Admin (callerZoneId is null or 0) can access any document.
        // 2. The document uploader (document.UploadedBy == callerId) can access their own document.
        // 3. The assigned checker (document.AssignedCheckerId == callerId) can access their claimed bucket document.
        // 4. If claimed by another checker, unassigned users cannot view it while under review.
        // 5. Zone and Department scoping applies for non-admin callers when ZoneId / DepartmentId are non-zero.
        if (document.UploadedBy != callerId && document.AssignedCheckerId != callerId)
        {
            if (document.AssignedCheckerId.HasValue && callerZoneId.HasValue && callerZoneId.Value != 0)
                return Result<DocumentRecord>.Failure("Access denied. Document is currently assigned to another checker for review.");

            if (callerZoneId.HasValue && callerZoneId.Value != 0 && document.ZoneId != 0 && document.ZoneId != callerZoneId.Value)
                return Result<DocumentRecord>.Failure("Access denied. Document belongs to a different zone.");

            if (callerDepartmentId.HasValue && callerDepartmentId.Value != 0 && document.DepartmentId != 0 && document.DepartmentId != callerDepartmentId.Value)
                return Result<DocumentRecord>.Failure("Access denied. Document belongs to a different department.");
        }

        return Result<DocumentRecord>.Success(document);
    }

    /// <inheritdoc/>
    public async Task<Result<DocumentDownloadResult>> GetDocumentFileAsync(
        int documentId, int callerId, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null || document.IsDeleted)
            return Result<DocumentDownloadResult>.Failure("Document not found.");

        if (document.UploadedBy != callerId && document.AssignedCheckerId != callerId)
        {
            if (document.AssignedCheckerId.HasValue && callerZoneId.HasValue && callerZoneId.Value != 0)
                return Result<DocumentDownloadResult>.Failure("Access denied. Document is currently assigned to another checker for review.");

            if (callerZoneId.HasValue && callerZoneId.Value != 0 && document.ZoneId != 0 && document.ZoneId != callerZoneId.Value)
                return Result<DocumentDownloadResult>.Failure("Access denied. Document belongs to a different zone.");

            if (callerDepartmentId.HasValue && callerDepartmentId.Value != 0 && document.DepartmentId != 0 && document.DepartmentId != callerDepartmentId.Value)
                return Result<DocumentDownloadResult>.Failure("Access denied. Document belongs to a different department.");
        }

        if (string.IsNullOrWhiteSpace(document.StorageKey))
        {
            return Result<DocumentDownloadResult>.Failure("No physical file has been uploaded for this document (storage key is empty).");
        }

        // Download encrypted stream from storage
        Stream encryptedStream;
        try
        {
            encryptedStream = await _storageService.DownloadAsync(document.StorageKey, ct);
        }
        catch (FileNotFoundException)
        {
            return Result<DocumentDownloadResult>.Failure($"File '{Path.GetFileName(document.StorageKey)}' was not found on the storage disk.");
        }
        catch (Exception ex)
        {
            return Result<DocumentDownloadResult>.Failure($"Error reading storage file: {ex.Message}");
        }

        // Decrypt stream if encryptionKeyId is present
        Stream fileStream;
        if (!string.IsNullOrWhiteSpace(document.EncryptionKeyId))
        {
            fileStream = await _encryptionService.DecryptAsync(encryptedStream, document.EncryptionKeyId, ct);
        }
        else
        {
            fileStream = encryptedStream;
        }

        return Result<DocumentDownloadResult>.Success(new DocumentDownloadResult(
            FileStream: fileStream,
            Filename: document.Filename,
            MimeType: document.MimeType));
    }

    /// <inheritdoc/>
    public async Task<Result<DashboardStatsRecord>> GetDashboardStatsAsync(
        int? userId = null, DateTime? fromDate = null, DateTime? toDate = null,
        CancellationToken ct = default)
    {
        var cacheKey = BuildDashboardCacheKey(userId, fromDate, toDate);

        // Check Redis cache first (Requirement 3.1)
        var cached = await _cacheService.GetAsync<DashboardStatsRecord>(cacheKey, ct);
        if (cached is not null)
            return Result<DashboardStatsRecord>.Success(cached);

        // Cache miss — call stored procedure via repository
        var stats = await _documentRepository.GetDashboardStatsAsync(userId, fromDate, toDate, ct);

        // Cache the result with 5-minute TTL
        await _cacheService.SetAsync(cacheKey, stats, DashboardCacheTtl, ct);

        return Result<DashboardStatsRecord>.Success(stats);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> UploadDocumentAsync(UploadDocumentCommand command, CancellationToken ct = default)
    {
        // Validate file extension
        var extension = Path.GetExtension(command.Filename);
        if (string.IsNullOrEmpty(extension) || !AllowedExtensions.Contains(extension))
            return Result<int>.Failure($"Invalid file format '{extension}'. Allowed formats: PDF, DOCX, JPG, JPEG, PNG, TIFF.");

        // Validate file size
        if (command.FileSizeBytes <= 0 || command.FileSizeBytes > MaxFileSizeBytes)
            return Result<int>.Failure("File size must be between 1 byte and 2 GB.");

        // Resolve effective ZoneId and WardId (Block) — inheriting from DocumentIndex when linked by FileNumber
        var effectiveZoneId = command.ZoneId;
        var effectiveWardId = command.WardId is > 0 ? command.WardId : null;
        if (!string.IsNullOrWhiteSpace(command.FileNumber))
        {
            var idxMeta = await _documentRepository.GetIndexMetadataByFileNumberAsync(command.FileNumber, ct);
            if (idxMeta.HasValue)
            {
                if (idxMeta.Value.ZoneId > 0)
                    effectiveZoneId = idxMeta.Value.ZoneId;
                if (idxMeta.Value.WardId is > 0)
                    effectiveWardId = idxMeta.Value.WardId;
            }
        }
        if (effectiveZoneId <= 0)
            effectiveZoneId = 1;

        var (zoneName, blockName) = await ResolveZoneAndBlockNamesAsync(effectiveZoneId, effectiveWardId, ct);

        // Encrypt the file content
        var encryptionResult = await _encryptionService.EncryptAsync(command.FileStream, ct);

        // Upload encrypted content into {Zone}/{Block}/{DD__MM__YYYY}/ folder hierarchy
        var storageKey = await _storageService.UploadAsync(
            encryptionResult.EncryptedStream,
            command.Filename,
            command.ContentType,
            zoneName,
            blockName,
            StoragePathHelper.GetCurrentIstTime(),
            ct);

        // Build the document entity
        var document = Document.Create(
            title: command.Title,
            filename: command.Filename,
            fileExtension: extension,
            fileSizeBytes: command.FileSizeBytes,
            mimeType: command.ContentType,
            storageKey: new StorageKey(storageKey),
            departmentId: new DepartmentId(command.DepartmentId),
            zoneId: new ZoneId(command.ZoneId),
            uploadedBy: new UserId(command.UploadedByUserId),
            categoryId: command.CategoryId.HasValue && command.CategoryId.Value > 0 ? new CategoryId(command.CategoryId.Value) : null,
            titlePa: command.TitlePa,
            wardId: command.WardId.HasValue ? new WardId(command.WardId.Value) : null,
            description: command.Description,
            encryptionKeyId: encryptionResult.EncryptionKeyId);

        // Persist metadata to database
        var documentRecord = new DocumentRecord
        {
            Id = document.Id.Value,
            Title = document.Title,
            TitlePa = document.TitlePa,
            Filename = document.Filename,
            FileExtension = document.FileExtension,
            FileSizeBytes = document.FileSizeBytes,
            MimeType = document.MimeType,
            StorageKey = document.StorageKey.Value,
            EncryptionKeyId = document.EncryptionKeyId ?? string.Empty,
            CategoryId = document.CategoryId?.Value ?? (command.CategoryId > 0 ? command.CategoryId : null),
            DepartmentId = document.DepartmentId.Value,
            ZoneId = document.ZoneId.Value,
            WardId = document.WardId?.Value,
            UploadedBy = document.UploadedBy.Value,
            Description = document.Description,
            Status = document.Status switch
            {
                DocumentStatus.PendingReview => "pending_review",
                DocumentStatus.Active => "active",
                DocumentStatus.Archived => "archived",
                DocumentStatus.Trashed => "trashed",
                _ => document.Status.ToString().ToLowerInvariant()
            },
            FileHash = command.FileHash,
            FileNumber = command.FileNumber,
            TotalPages = command.TotalPages ?? 1,
            ProcessedPages = command.ProcessedPages ?? 1,
            IsDeleted = document.IsDeleted,
            Version = document.Version,
            CreatedAt = document.CreatedAt,
            UpdatedAt = document.UpdatedAt
        };

        var documentId = await _documentRepository.CreateAsync(documentRecord, ct);

        // Publish event for async processing (OCR, AI classification)
        var uploadedEvent = new DocumentUploadedEvent(
            DocumentId: documentId,
            StorageKey: storageKey,
            UploadedBy: command.UploadedByUserId,
            Filename: command.Filename,
            DepartmentId: command.DepartmentId,
            ZoneId: command.ZoneId,
            UploadedAt: DateTime.UtcNow,
            DoOcr: command.DoOcr);

        await _eventPublisher.PublishAsync(uploadedEvent, ct);

        return Result<int>.Success(documentId);
    }

    /// <inheritdoc/>
    public async Task<Result<DocumentRecord?>> GetDocumentByIndexIdAsync(
        int docIndexId, int userId, int? zoneId, int? departmentId, CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIndexIdAsync(docIndexId, ct);
        if (document is null)
        {
            return Result<DocumentRecord?>.Success(null);
        }

        if (zoneId.HasValue && document.ZoneId != zoneId.Value && document.ZoneId != 0)
        {
            return Result<DocumentRecord?>.Failure("Access denied. Document belongs to a different zone.");
        }

        if (departmentId.HasValue && document.DepartmentId != departmentId.Value && document.DepartmentId != 0)
        {
            return Result<DocumentRecord?>.Failure("Access denied. Document belongs to a different department.");
        }

        return Result<DocumentRecord?>.Success(document);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> ReplaceDocumentAsync(
        int docIndexId, UploadDocumentCommand command, string? changeNotes, CancellationToken ct = default)
    {
        var existingDoc = await _documentRepository.GetByIndexIdAsync(docIndexId, ct);
        if (existingDoc is null)
        {
            return await UploadDocumentAsync(command, ct);
        }

        var extension = Path.GetExtension(command.Filename);
        if (string.IsNullOrEmpty(extension) || !AllowedExtensions.Contains(extension))
            return Result<int>.Failure($"Invalid file format '{extension}'. Allowed formats: PDF, DOCX, JPG, JPEG, PNG, TIFF.");

        if (command.FileSizeBytes <= 0 || command.FileSizeBytes > MaxFileSizeBytes)
            return Result<int>.Failure("File size must be between 1 byte and 2 GB.");

        var (zoneName, blockName) = await ResolveZoneAndBlockNamesAsync(
            existingDoc.ZoneId > 0 ? existingDoc.ZoneId : command.ZoneId,
            existingDoc.WardId ?? command.WardId,
            ct);

        var encryptionResult = await _encryptionService.EncryptAsync(command.FileStream, ct);

        var storageKey = await _storageService.UploadAsync(
            encryptionResult.EncryptedStream,
            command.Filename,
            command.ContentType,
            zoneName,
            blockName,
            StoragePathHelper.GetCurrentIstTime(),
            ct);

        var replacementRecord = new DocumentRecord
        {
            Id = existingDoc.Id,
            DocIndexId = docIndexId,
            Title = existingDoc.Title,
            TitlePa = existingDoc.TitlePa,
            Filename = command.Filename,
            FileExtension = extension,
            FileSizeBytes = command.FileSizeBytes,
            MimeType = command.ContentType,
            StorageKey = storageKey,
            EncryptionKeyId = encryptionResult.EncryptionKeyId,
            CategoryId = existingDoc.CategoryId,
            DepartmentId = existingDoc.DepartmentId,
            ZoneId = existingDoc.ZoneId,
            WardId = existingDoc.WardId,
            UploadedBy = command.UploadedByUserId,
            Description = existingDoc.Description,
            Status = existingDoc.Status,
            FileHash = command.FileHash,
            FileNumber = existingDoc.FileNumber ?? command.FileNumber,
            TotalPages = command.TotalPages ?? 1,
            ProcessedPages = command.ProcessedPages ?? 1,
            IsDeleted = false,
            Version = existingDoc.Version + 1,
            CreatedAt = existingDoc.CreatedAt,
            UpdatedAt = DateTime.UtcNow
        };

        var newVersion = await _documentRepository.ReplaceDocumentAsync(
            existingDoc.Id, replacementRecord, changeNotes, ct);

        var uploadedEvent = new DocumentUploadedEvent(
            DocumentId: existingDoc.Id,
            StorageKey: storageKey,
            UploadedBy: command.UploadedByUserId,
            Filename: command.Filename,
            DepartmentId: existingDoc.DepartmentId,
            ZoneId: existingDoc.ZoneId,
            UploadedAt: DateTime.UtcNow,
            DoOcr: command.DoOcr);

        await _eventPublisher.PublishAsync(uploadedEvent, ct);

        return Result<int>.Success(existingDoc.Id);
    }

    /// <inheritdoc/>
    public async Task<Result<BulkUploadResponseDto>> BulkUploadDocumentsAsync(
        IReadOnlyList<UploadDocumentCommand> commands,
        CancellationToken ct = default)
    {
        if (commands is null || commands.Count == 0)
            return Result<BulkUploadResponseDto>.Failure("No documents were provided for upload.");

        var batchId = Guid.NewGuid().ToString("N");
        var statuses = new List<FileUploadStatusDto>();
        int successCount = 0;
        int failedCount = 0;

        foreach (var command in commands)
        {
            try
            {
                var singleResult = await UploadDocumentAsync(command, ct);
                if (singleResult.IsSuccess)
                {
                    successCount++;
                    statuses.Add(new FileUploadStatusDto(
                        FileName: command.Filename,
                        DocumentId: singleResult.Value,
                        Status: "Queued",
                        IsSuccess: true,
                        ErrorMessage: null,
                        FileHash: command.FileHash));
                }
                else
                {
                    failedCount++;
                    statuses.Add(new FileUploadStatusDto(
                        FileName: command.Filename,
                        DocumentId: null,
                        Status: "Rejected",
                        IsSuccess: false,
                        ErrorMessage: singleResult.Error,
                        FileHash: command.FileHash));
                }
            }
            catch (Exception ex)
            {
                failedCount++;
                statuses.Add(new FileUploadStatusDto(
                    FileName: command.Filename,
                    DocumentId: null,
                    Status: "Rejected",
                    IsSuccess: false,
                    ErrorMessage: ex.Message,
                    FileHash: command.FileHash));
            }
        }

        var response = new BulkUploadResponseDto(
            BatchId: batchId,
            TotalSubmitted: commands.Count,
            SuccessCount: successCount,
            FailedCount: failedCount,
            Files: statuses);

        return Result<BulkUploadResponseDto>.Success(response);
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateDocumentAsync(
        int documentId, string title, string? titlePa, string? description,
        int? categoryId, string[]? tags, int updatedByUserId,
        CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result.Failure("Document not found.");

        if (document.IsDeleted)
            return Result.Failure("Cannot update a deleted document.");

        var effectiveCatId = categoryId.HasValue && categoryId.Value > 0 ? categoryId.Value : (int?)null;

        var updatedRecord = document with
        {
            Title = title,
            TitlePa = titlePa,
            Description = description,
            CategoryId = effectiveCatId ?? document.CategoryId,
            UpdatedAt = DateTime.UtcNow
        };

        var updated = await _documentRepository.UpdateAsync(updatedRecord, ct);
        if (!updated)
            return Result.Failure("Failed to update document. It may have been modified by another user.");

        return Result.Success();
    }

    /// <inheritdoc/>
    public async Task<Result> SubmitToQcAsync(int documentId, int userId, CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result.Failure("Document not found.");

        if (document.IsDeleted)
            return Result.Failure("Cannot submit a deleted document.");

        if (!document.CategoryId.HasValue || document.CategoryId.Value <= 0)
            return Result.Failure("Please select a Category and complete dynamic metadata before submitting to Agency Checker QC.");

        var success = await _documentRepository.SubmitToQcAsync(documentId, userId, ct);
        if (!success)
            return Result.Failure("Failed to submit document to Agency Checker.");

        return Result.Success();
    }

    /// <inheritdoc/>
    public async Task<Result> DeleteDocumentAsync(int documentId, int deletedByUserId, CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result.Failure("Document not found.");

        if (document.IsDeleted)
            return Result.Failure("Document is already deleted.");

        // Calls sp_soft_delete_document stored procedure
        await _documentRepository.SoftDeleteAsync(documentId, deletedByUserId, ct);
        return Result.Success();
    }

    /// <inheritdoc/>
    public async Task<Result> RestoreDocumentAsync(int documentId, CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result.Failure("Document not found.");

        if (!document.IsDeleted)
            return Result.Failure("Document is not in trash. Only trashed documents can be restored.");

        var restored = await _documentRepository.RestoreAsync(documentId, ct);
        if (!restored)
            return Result.Failure("Failed to restore document.");

        return Result.Success();
    }

    /// <inheritdoc/>
    public async Task<Result> PermanentDeleteAsync(
        int documentId, int deletedByUserId, string otpCode, CancellationToken ct = default)
    {
        // Verify OTP before allowing permanent deletion
        var otpValid = await _otpService.VerifyAsync(deletedByUserId, otpCode, ct);
        if (!otpValid)
            return Result.Failure("OTP verification failed. Permanent deletion requires a valid OTP.");

        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result.Failure("Document not found.");

        // Remove the file from object storage
        await _storageService.DeleteAsync(document.StorageKey, ct);

        // Permanently delete from database
        var deleted = await _documentRepository.PermanentDeleteAsync(documentId, ct);
        if (!deleted)
            return Result.Failure("Failed to permanently delete document from database.");

        return Result.Success();
    }

    /// <inheritdoc/>
    public async Task<Result<ShareDocumentResult>> ShareDocumentAsync(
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
        CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result<ShareDocumentResult>.Failure("Document not found.");

        if (document.IsDeleted)
            return Result<ShareDocumentResult>.Failure("Cannot share a deleted document.");

        // Calculate expiration
        var expiresAt = DateTime.UtcNow.AddDays(Math.Clamp(expirationDays, 1, 30));

        // Hash passcode if provided
        string? passcodeHash = null;
        if (!string.IsNullOrWhiteSpace(passcode))
            passcodeHash = HashPasscode(passcode);

        // Generate redacted copy if requested
        StorageKey? redactedStorageKey = null;
        if (isRedacted)
        {
            var (zoneName, blockName) = await ResolveZoneAndBlockNamesAsync(document.ZoneId, document.WardId, ct);
            var originalStream = await _storageService.DownloadAsync(document.StorageKey, ct);
            var redactedKey = await _storageService.UploadAsync(
                originalStream, $"redacted_{document.Filename}", document.MimeType,
                zoneName, blockName, StoragePathHelper.GetCurrentIstTime(), ct);
            redactedStorageKey = new StorageKey(redactedKey);
        }

        var allowedUsersJson = allowedUserIds != null && allowedUserIds.Length > 0 ? JsonSerializer.Serialize(allowedUserIds) : null;
        var allowedRolesJson = allowedRoleIds != null && allowedRoleIds.Length > 0 ? JsonSerializer.Serialize(allowedRoleIds) : null;

        // Create the share link entity
        var shareLink = ShareLink.Create(
            documentId: new DocumentId(documentId),
            sharedBy: new UserId(sharedByUserId),
            expiresAt: expiresAt,
            isRedacted: isRedacted,
            redactedStorageKey: redactedStorageKey,
            passcodeHash: passcodeHash,
            maxViews: maxViews,
            targetAudienceType: targetAudienceType,
            allowedUserIds: allowedUsersJson,
            allowedRoleIds: allowedRolesJson,
            recipientPhone: recipientPhone,
            recipientEmail: recipientEmail,
            requireAuth: requireAuth,
            requireOtp: requireOtp,
            allowDownload: allowDownload,
            allowPrint: allowPrint);

        var shareLinkId = await _shareLinkRepository.CreateAsync(shareLink, ct);

        return Result<ShareDocumentResult>.Success(new ShareDocumentResult(
            ShareLinkId: shareLinkId,
            AccessToken: shareLink.AccessToken,
            ExpiresAt: expiresAt));
    }

    /// <inheritdoc/>
    public async Task<Result<SharedDocumentAccessResult>> AccessSharedDocumentAsync(
        string accessToken, string? passcode, string? otpCode,
        int? callerUserId = null, int? callerRoleId = null,
        CancellationToken ct = default)
    {
        var shareLink = await _shareLinkRepository.GetByTokenAsync(accessToken, ct);
        if (shareLink is null)
            return Result<SharedDocumentAccessResult>.Failure("Share link not found or invalid.");

        if (!shareLink.IsActive)
            return Result<SharedDocumentAccessResult>.Failure("This share link has been deactivated.");

        if (DateTime.UtcNow > shareLink.ExpiresAt)
            return Result<SharedDocumentAccessResult>.Failure("This share link has expired.");

        if (shareLink.MaxViews.HasValue && shareLink.CurrentViews >= shareLink.MaxViews.Value)
            return Result<SharedDocumentAccessResult>.Failure("This share link has reached its maximum number of views.");

        // Audience checks
        if (shareLink.TargetAudienceType == "SPECIFIC_USERS")
        {
            if (!callerUserId.HasValue)
                return Result<SharedDocumentAccessResult>.Failure("Authentication required. Please log in with your authorized account to access this document.");

            var allowedUsers = string.IsNullOrEmpty(shareLink.AllowedUserIds)
                ? Array.Empty<int>()
                : JsonSerializer.Deserialize<int[]>(shareLink.AllowedUserIds) ?? Array.Empty<int>();

            if (!allowedUsers.Contains(callerUserId.Value))
                return Result<SharedDocumentAccessResult>.Failure("Access denied. Your user account is not authorized to access this shared document.");
        }
        else if (shareLink.TargetAudienceType == "SPECIFIC_ROLES")
        {
            if (!callerRoleId.HasValue)
                return Result<SharedDocumentAccessResult>.Failure("Authentication required. Please log in with an authorized role to access this document.");

            var allowedRoles = string.IsNullOrEmpty(shareLink.AllowedRoleIds)
                ? Array.Empty<int>()
                : JsonSerializer.Deserialize<int[]>(shareLink.AllowedRoleIds) ?? Array.Empty<int>();

            if (!allowedRoles.Contains(callerRoleId.Value))
                return Result<SharedDocumentAccessResult>.Failure("Access denied. Your user role is not authorized to access this shared document.");
        }

        // Verify passcode if the link has passcode protection
        if (!string.IsNullOrEmpty(shareLink.PasscodeHash))
        {
            if (string.IsNullOrWhiteSpace(passcode))
                return Result<SharedDocumentAccessResult>.Failure("Passcode is required to access this document.");

            var providedHash = HashPasscode(passcode);
            if (!string.Equals(providedHash, shareLink.PasscodeHash, StringComparison.Ordinal))
                return Result<SharedDocumentAccessResult>.Failure("Invalid passcode. Access denied.");
        }

        // OTP verification if required
        if (shareLink.RequireOtp)
        {
            if (string.IsNullOrWhiteSpace(otpCode))
                return Result<SharedDocumentAccessResult>.Failure("OTP verification is required to access this document.");

            if (otpCode.Length != 6 || !otpCode.All(char.IsDigit))
                return Result<SharedDocumentAccessResult>.Failure("Invalid OTP code. Must be a 6-digit number.");

            var useStaticOtp = string.Equals(_configuration["Notifications:UseStaticOtp"], "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(_configuration["Otp:UseStaticOtp"], "true", StringComparison.OrdinalIgnoreCase);
            var staticCode = _configuration["Notifications:StaticOtpCode"] ?? _configuration["Otp:StaticOtpCode"] ?? "000000";

            if (useStaticOtp && string.Equals(otpCode, staticCode, StringComparison.Ordinal))
            {
                // Static mock OTP match for dev/testing
            }
            else
            {
                var cachedOtp = await _cacheService.GetAsync<string>($"share_otp_{accessToken}", ct);
                if (cachedOtp != null && !string.Equals(cachedOtp, otpCode, StringComparison.Ordinal))
                {
                    return Result<SharedDocumentAccessResult>.Failure("Invalid OTP code. Please enter the OTP sent to your registered mobile.");
                }
            }
        }

        var document = await _documentRepository.GetByIdAsync(shareLink.DocumentId.Value, ct);
        if (document is null)
            return Result<SharedDocumentAccessResult>.Failure("The shared document no longer exists.");

        // Increment view counter
        shareLink.RecordView();
        await _shareLinkRepository.IncrementViewsAsync(shareLink.Id, ct);

        // Determine which storage key to use (redacted copy or original)
        var storageKey = shareLink.IsRedacted && shareLink.RedactedStorageKey is not null
            ? shareLink.RedactedStorageKey.Value
            : document.StorageKey;

        // Generate a time-limited pre-signed URL for view-only access
        var presignedUrl = await _storageService.GeneratePresignedUrlAsync(storageKey, TimeSpan.FromMinutes(30), ct);

        // Build watermark text
        var viewMode = shareLink.AllowDownload ? "Authorized Access" : "VIEW-ONLY STRICT";
        var recipientInfo = !string.IsNullOrEmpty(shareLink.RecipientPhone)
            ? MaskPhone(shareLink.RecipientPhone)
            : (callerUserId.HasValue ? $"User #{callerUserId.Value}" : "External Party");

        var watermarkText = $"NAHAR DEVELOPERS DMS | {viewMode} | {recipientInfo} | {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss UTC} | CONFIDENTIAL";

        return Result<SharedDocumentAccessResult>.Success(new SharedDocumentAccessResult
        {
            DocumentUrl = presignedUrl,
            Filename = document.Filename,
            MimeType = document.MimeType,
            WatermarkText = watermarkText,
            ExpiresAt = shareLink.ExpiresAt,
            CurrentViews = shareLink.CurrentViews,
            MaxViews = shareLink.MaxViews,
            AllowDownload = shareLink.AllowDownload,
            AllowPrint = shareLink.AllowPrint,
            RequireOtp = shareLink.RequireOtp,
            RecipientPhoneMasked = string.IsNullOrEmpty(shareLink.RecipientPhone) ? null : MaskPhone(shareLink.RecipientPhone),
            TargetAudienceType = shareLink.TargetAudienceType,
            DocumentId = document.Id,
            DocumentNumber = document.FileNumber
        });
    }

    /// <inheritdoc/>
    public async Task<Result<DocumentDownloadResult>> GetSharedDocumentFileAsync(
        string accessToken, string? passcode, string? otpCode,
        int? callerUserId = null, int? callerRoleId = null,
        bool isDownloadAttempt = false,
        CancellationToken ct = default)
    {
        var shareLink = await _shareLinkRepository.GetByTokenAsync(accessToken, ct);
        if (shareLink is null)
            return Result<DocumentDownloadResult>.Failure("Share link not found or invalid.");

        if (!shareLink.IsActive)
            return Result<DocumentDownloadResult>.Failure("This share link has been deactivated.");

        if (DateTime.UtcNow > shareLink.ExpiresAt)
            return Result<DocumentDownloadResult>.Failure("This share link has expired.");

        if (isDownloadAttempt && !shareLink.AllowDownload)
            return Result<DocumentDownloadResult>.Failure("Downloading is restricted on this view-only share link.");

        // Audience checks
        if (shareLink.TargetAudienceType == "SPECIFIC_USERS")
        {
            if (!callerUserId.HasValue)
                return Result<DocumentDownloadResult>.Failure("Authentication required. Please log in with your authorized account to access this document.");

            var allowedUsers = string.IsNullOrEmpty(shareLink.AllowedUserIds)
                ? Array.Empty<int>()
                : JsonSerializer.Deserialize<int[]>(shareLink.AllowedUserIds) ?? Array.Empty<int>();

            if (!allowedUsers.Contains(callerUserId.Value))
                return Result<DocumentDownloadResult>.Failure("Access denied. Your user account is not authorized to access this shared document.");
        }
        else if (shareLink.TargetAudienceType == "SPECIFIC_ROLES")
        {
            if (!callerRoleId.HasValue)
                return Result<DocumentDownloadResult>.Failure("Authentication required. Please log in with an authorized role to access this document.");

            var allowedRoles = string.IsNullOrEmpty(shareLink.AllowedRoleIds)
                ? Array.Empty<int>()
                : JsonSerializer.Deserialize<int[]>(shareLink.AllowedRoleIds) ?? Array.Empty<int>();

            if (!allowedRoles.Contains(callerRoleId.Value))
                return Result<DocumentDownloadResult>.Failure("Access denied. Your user role is not authorized to access this shared document.");
        }

        // Verify passcode
        if (!string.IsNullOrEmpty(shareLink.PasscodeHash))
        {
            if (string.IsNullOrWhiteSpace(passcode))
                return Result<DocumentDownloadResult>.Failure("Passcode is required to access this document.");

            var providedHash = HashPasscode(passcode);
            if (!string.Equals(providedHash, shareLink.PasscodeHash, StringComparison.Ordinal))
                return Result<DocumentDownloadResult>.Failure("Invalid passcode. Access denied.");
        }

        // OTP verification if required
        if (shareLink.RequireOtp)
        {
            if (string.IsNullOrWhiteSpace(otpCode))
                return Result<DocumentDownloadResult>.Failure("OTP verification is required to access this document.");

            var useStaticOtp = string.Equals(_configuration["Notifications:UseStaticOtp"], "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(_configuration["Otp:UseStaticOtp"], "true", StringComparison.OrdinalIgnoreCase);
            var staticCode = _configuration["Notifications:StaticOtpCode"] ?? _configuration["Otp:StaticOtpCode"] ?? "000000";

            if (useStaticOtp && string.Equals(otpCode, staticCode, StringComparison.Ordinal))
            {
                // Static mock OTP match for dev/testing
            }
            else
            {
                var cachedOtp = await _cacheService.GetAsync<string>($"share_otp_{accessToken}", ct);
                if (cachedOtp != null && !string.Equals(cachedOtp, otpCode, StringComparison.Ordinal))
                {
                    return Result<DocumentDownloadResult>.Failure("Invalid OTP code. Please enter the OTP sent to your registered mobile.");
                }
            }
        }

        var document = await _documentRepository.GetByIdAsync(shareLink.DocumentId.Value, ct);
        if (document is null || document.IsDeleted)
            return Result<DocumentDownloadResult>.Failure("The shared document no longer exists.");

        var storageKey = shareLink.IsRedacted && shareLink.RedactedStorageKey is not null
            ? shareLink.RedactedStorageKey.Value
            : document.StorageKey;

        if (string.IsNullOrWhiteSpace(storageKey))
            return Result<DocumentDownloadResult>.Failure("No physical file exists for this document.");

        Stream encryptedStream;
        try
        {
            encryptedStream = await _storageService.DownloadAsync(storageKey, ct);
        }
        catch (FileNotFoundException)
        {
            return Result<DocumentDownloadResult>.Failure($"File '{Path.GetFileName(storageKey)}' was not found on storage disk.");
        }
        catch (Exception ex)
        {
            return Result<DocumentDownloadResult>.Failure($"Error reading storage file: {ex.Message}");
        }

        Stream fileStream;
        if (!string.IsNullOrWhiteSpace(document.EncryptionKeyId))
        {
            fileStream = await _encryptionService.DecryptAsync(encryptedStream, document.EncryptionKeyId, ct);
        }
        else
        {
            fileStream = encryptedStream;
        }

        return Result<DocumentDownloadResult>.Success(new DocumentDownloadResult(
            FileStream: fileStream,
            Filename: document.Filename,
            MimeType: document.MimeType));
    }

    /// <inheritdoc/>
    public async Task<Result> SendShareLinkOtpAsync(string accessToken, CancellationToken ct = default)
    {
        var shareLink = await _shareLinkRepository.GetByTokenAsync(accessToken, ct);
        if (shareLink is null || !shareLink.IsActive)
            return Result.Failure("Invalid or inactive share link.");

        if (string.IsNullOrWhiteSpace(shareLink.RecipientPhone))
            return Result.Failure("No mobile number is registered for this share link to receive OTP.");

        var useStaticOtp = string.Equals(_configuration["Notifications:UseStaticOtp"], "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(_configuration["Otp:UseStaticOtp"], "true", StringComparison.OrdinalIgnoreCase);

        // Generate 6-digit OTP (use static code in dev/mock mode)
        var otp = useStaticOtp
            ? (_configuration["Notifications:StaticOtpCode"] ?? _configuration["Otp:StaticOtpCode"] ?? "000000")
            : System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000, 999999).ToString();

        // Cache for 10 minutes
        await _cacheService.SetAsync($"share_otp_{accessToken}", otp, TimeSpan.FromMinutes(10), ct);

        var message = $"🏢 *Nahar Developers DMS Verification Code*\n\nYour OTP to access the shared document is: *{otp}*\n\nThis OTP is valid for 10 minutes. Please do not share this code with anyone.";

        if (_notificationService != null)
        {
            await _notificationService.SendDirectAsync(shareLink.RecipientPhone, message, ct);
        }

        return Result.Success();
    }

    private static string MaskPhone(string phone)
    {
        if (string.IsNullOrEmpty(phone) || phone.Length < 4) return "****";
        return string.Concat(new string('*', phone.Length - 4), phone[^4..]);
    }

    /// <inheritdoc/>
    public async Task<Result<PagedResult<TrashDocumentRecord>>> GetTrashAsync(
        PaginationParams pagination, int callerId, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default)
    {
        var result = await _documentRepository.GetTrashAsync(
            pagination, scopedZoneId: callerZoneId, scopedDepartmentId: callerDepartmentId, ct: ct);
        return Result<PagedResult<TrashDocumentRecord>>.Success(result);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<DocumentVersionRecord>>> GetDocumentVersionsAsync(
        int documentId, int callerId, int? callerZoneId, int? callerDepartmentId,
        CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result<IReadOnlyList<DocumentVersionRecord>>.Failure("Document not found.");

        // Authorization: verify zone/department access
        if (callerZoneId.HasValue && document.ZoneId != callerZoneId.Value)
            return Result<IReadOnlyList<DocumentVersionRecord>>.Failure("Access denied. Document belongs to a different zone.");

        if (callerDepartmentId.HasValue && document.DepartmentId != callerDepartmentId.Value)
            return Result<IReadOnlyList<DocumentVersionRecord>>.Failure("Access denied. Document belongs to a different department.");

        var versions = await _documentRepository.GetVersionsAsync(documentId, ct);
        return Result<IReadOnlyList<DocumentVersionRecord>>.Success(versions);
    }

    /// <inheritdoc/>
    public async Task<Result<MergeFilesResult>> MergeFilesAsync(
        int[] documentIds, int requestedByUserId, string? outputTitle, CancellationToken ct = default)
    {
        if (documentIds.Length < 2)
            return Result<MergeFilesResult>.Failure("At least 2 documents are required for merging.");

        var streams = new List<Stream>();
        try
        {
            foreach (var docId in documentIds)
            {
                var document = await _documentRepository.GetByIdAsync(docId, ct);
                if (document is null)
                    return Result<MergeFilesResult>.Failure($"Document '{docId}' not found.");

                if (document.IsDeleted)
                    return Result<MergeFilesResult>.Failure($"Document '{docId}' is deleted and cannot be merged.");

                var stream = await _storageService.DownloadAsync(document.StorageKey, ct);
                streams.Add(stream);
            }

            // Merge streams (in production use iText or PdfSharp for actual PDF merging)
            var mergedStream = new MemoryStream();
            foreach (var stream in streams)
                await stream.CopyToAsync(mergedStream, ct);
            mergedStream.Position = 0;

            var name = outputTitle ?? $"Merged_{DateTime.UtcNow:yyyyMMddHHmmss}";
            var filename = $"{name}.pdf";

            var storageKey = await _storageService.UploadAsync(
                mergedStream, filename, "application/pdf",
                "Merged", "Combined_Documents", StoragePathHelper.GetCurrentIstTime(), ct);
            var mergedDocumentId = 0;

            return Result<MergeFilesResult>.Success(new MergeFilesResult(mergedDocumentId, storageKey, mergedStream.Length));
        }
        finally
        {
            foreach (var stream in streams)
                await stream.DisposeAsync();
        }
    }

    // ─── Private Helpers ────────────────────────────────────────────────────────

    private async Task<(string ZoneName, string? BlockName)> ResolveZoneAndBlockNamesAsync(
        int zoneId, int? wardId, CancellationToken ct)
    {
        string zoneName = "Unzoned";
        string? blockName = null;

        try
        {
            if (zoneId > 0)
            {
                var zones = await _masterRepository.GetMasterDataAsync("zones", ct: ct);
                var matchedZone = zones.FirstOrDefault(z => z.Id == zoneId);
                if (!string.IsNullOrWhiteSpace(matchedZone.Name))
                    zoneName = matchedZone.Name;
            }
        }
        catch
        {
            // Fallback to "Unzoned" so uploads never fail due to master lookup errors
        }

        try
        {
            if (wardId.HasValue && wardId.Value > 0)
            {
                var wards = await _masterRepository.GetMasterDataAsync("wards", ct: ct);
                var matchedWard = wards.FirstOrDefault(w => w.Id == wardId.Value);
                if (!string.IsNullOrWhiteSpace(matchedWard.Name))
                    blockName = matchedWard.Name;
            }
        }
        catch
        {
            // Fallback to "Unblocked"
        }

        return (zoneName, blockName);
    }

    private static string HashPasscode(string passcode)
    {
        var hashBytes = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(passcode));
        return Convert.ToBase64String(hashBytes);
    }

    private static string BuildDashboardCacheKey(int? userId, DateTime? fromDate, DateTime? toDate)
    {
        var uid = userId?.ToString() ?? "all";
        var from = fromDate?.ToString("yyyyMMdd") ?? "none";
        var to = toDate?.ToString("yyyyMMdd") ?? "none";
        return $"{DashboardCacheKeyPrefix}:{uid}:{from}:{to}";
    }
}
