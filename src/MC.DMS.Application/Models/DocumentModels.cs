namespace MC.DMS.Application.Models;

/// <summary>
/// Command to access a shared document by token. Validates passcode, expiration,
/// increments view counter, and returns the document for view-only watermarked access.
/// </summary>
public sealed record SharedDocumentAccessResult
{
    public required string DocumentUrl { get; init; }
    public required string Filename { get; init; }
    public required string MimeType { get; init; }
    public required string WatermarkText { get; init; }
    public required DateTime ExpiresAt { get; init; }
    public required int CurrentViews { get; init; }
    public int? MaxViews { get; init; }
    public bool AllowDownload { get; init; } = false;
    public bool AllowPrint { get; init; } = false;
    public bool RequireOtp { get; init; } = false;
    public string? RecipientPhoneMasked { get; init; }
    public string TargetAudienceType { get; init; } = "ANYONE_WITH_PASSCODE";
    public int DocumentId { get; init; }
    public string? DocumentNumber { get; init; }
}

/// <summary>
/// Result of retrieving a decrypted document file stream for viewing or downloading.
/// </summary>
public sealed record DocumentDownloadResult(
    Stream FileStream,
    string Filename,
    string MimeType);

/// <summary>
/// Result of a merge operation containing the merged document's storage key.
/// </summary>
public sealed record MergeFilesResult(
    int MergedDocumentId,
    string StorageKey,
    long FileSizeBytes);

/// <summary>
/// Result of a share document operation containing the generated access token and link.
/// </summary>
public sealed record ShareDocumentResult(
    int ShareLinkId,
    string AccessToken,
    DateTime ExpiresAt);

/// <summary>
/// Command to upload a new document with metadata and file content.
/// </summary>
public sealed record UploadDocumentCommand
{
    public required string Title { get; init; }
    public string? TitlePa { get; init; }
    public required string Filename { get; init; }
    public required Stream FileStream { get; init; }
    public required long FileSizeBytes { get; init; }
    public required string ContentType { get; init; }
    public int? CategoryId { get; init; }
    public required int DepartmentId { get; init; }
    public required int ZoneId { get; init; }
    public int? WardId { get; init; }
    public required int UploadedByUserId { get; init; }
    public string? Description { get; init; }
    public string[]? Tags { get; init; }
    public bool DoOcr { get; init; } = true;
    public string? CorrectionSuggestion { get; init; }
    public string? FileHash { get; init; }
    public int? TotalPages { get; init; }
    public int? ProcessedPages { get; init; }
    public string? FileNumber { get; init; }
}

/// <summary>
/// Status item for a single file in a multi-file batch upload operation.
/// </summary>
public sealed record FileUploadStatusDto(
    string FileName,
    int? DocumentId,
    string Status,
    bool IsSuccess,
    string? ErrorMessage,
    string? FileHash);

/// <summary>
/// Response DTO for a multi-file batch upload request.
/// </summary>
public sealed record BulkUploadResponseDto(
    string BatchId,
    int TotalSubmitted,
    int SuccessCount,
    int FailedCount,
    IReadOnlyList<FileUploadStatusDto> Files);

