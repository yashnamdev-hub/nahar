using MC.DMS.Domain.Enums;
using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a document in the MC Ludhiana DMS system.
/// Contains status transition methods with invariant checks for the document lifecycle.
/// </summary>
public class Document
{
    public DocumentId Id { get; private set; }
    public string Title { get; private set; } = default!;
    public string? TitlePa { get; private set; }
    public string Filename { get; private set; } = default!;
    public string FileExtension { get; private set; } = default!;
    public long FileSizeBytes { get; private set; }
    public string MimeType { get; private set; } = default!;
    public StorageKey StorageKey { get; private set; }
    public string? EncryptionKeyId { get; private set; }
    public CategoryId? CategoryId { get; private set; }
    public DepartmentId DepartmentId { get; private set; }
    public ZoneId ZoneId { get; private set; }
    public WardId? WardId { get; private set; }
    public UserId UploadedBy { get; private set; }
    public string? Description { get; private set; }
    public string? ExtractedText { get; private set; }
    public OcrLanguage? OcrLanguage { get; private set; }
    public decimal? OcrConfidence { get; private set; }
    public string? AiClassification { get; private set; }
    public decimal? AiConfidence { get; private set; }
    public DocumentStatus Status { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTime? DeletedAt { get; private set; }
    public UserId? DeletedBy { get; private set; }
    public DateTime? RetentionExpiresAt { get; private set; }
    public int Version { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private Document() { }

    /// <summary>
    /// Creates a new Document with validation. Initial status is PendingReview.
    /// </summary>
    public static Document Create(
        string title,
        string filename,
        string fileExtension,
        long fileSizeBytes,
        string mimeType,
        StorageKey storageKey,
        DepartmentId departmentId,
        ZoneId zoneId,
        UserId uploadedBy,
        CategoryId? categoryId = null,
        string? titlePa = null,
        WardId? wardId = null,
        string? description = null,
        string? encryptionKeyId = null,
        DateTime? retentionExpiresAt = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Document title cannot be empty.", nameof(title));

        if (title.Length > 255)
            throw new ArgumentException("Document title cannot exceed 255 characters.", nameof(title));

        if (string.IsNullOrWhiteSpace(filename))
            throw new ArgumentException("Filename cannot be empty.", nameof(filename));

        if (string.IsNullOrWhiteSpace(fileExtension))
            throw new ArgumentException("File extension cannot be empty.", nameof(fileExtension));

        if (fileSizeBytes <= 0)
            throw new ArgumentException("File size must be greater than zero.", nameof(fileSizeBytes));

        if (fileSizeBytes > 2048L * 1024 * 1024) // 2 GB max
            throw new ArgumentException("File size cannot exceed 2 GB.", nameof(fileSizeBytes));

        if (string.IsNullOrWhiteSpace(mimeType))
            throw new ArgumentException("MIME type cannot be empty.", nameof(mimeType));

        var now = DateTime.UtcNow;

        return new Document
        {
            Id = 0,
            Title = title.Trim(),
            TitlePa = titlePa?.Trim(),
            Filename = filename.Trim(),
            FileExtension = fileExtension.Trim().ToLowerInvariant(),
            FileSizeBytes = fileSizeBytes,
            MimeType = mimeType.Trim().ToLowerInvariant(),
            StorageKey = storageKey,
            EncryptionKeyId = encryptionKeyId,
            CategoryId = categoryId,
            DepartmentId = departmentId,
            ZoneId = zoneId,
            WardId = wardId,
            UploadedBy = uploadedBy,
            Description = description?.Trim(),
            Status = DocumentStatus.PendingReview,
            IsDeleted = false,
            Version = 1,
            RetentionExpiresAt = retentionExpiresAt,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a Document from persistence (no validation, used by mappers).
    /// </summary>
    public static Document Reconstitute(
        DocumentId id, string title, string? titlePa, string filename,
        string fileExtension, long fileSizeBytes, string mimeType,
        StorageKey storageKey, string? encryptionKeyId, CategoryId? categoryId,
        DepartmentId departmentId, ZoneId zoneId, WardId? wardId,
        UserId uploadedBy, string? description, string? extractedText,
        OcrLanguage? ocrLanguage, decimal? ocrConfidence, string? aiClassification,
        decimal? aiConfidence, DocumentStatus status, bool isDeleted,
        DateTime? deletedAt, UserId? deletedBy, DateTime? retentionExpiresAt,
        int version, DateTime createdAt, DateTime updatedAt)
    {
        return new Document
        {
            Id = id,
            Title = title,
            TitlePa = titlePa,
            Filename = filename,
            FileExtension = fileExtension,
            FileSizeBytes = fileSizeBytes,
            MimeType = mimeType,
            StorageKey = storageKey,
            EncryptionKeyId = encryptionKeyId,
            CategoryId = categoryId,
            DepartmentId = departmentId,
            ZoneId = zoneId,
            WardId = wardId,
            UploadedBy = uploadedBy,
            Description = description,
            ExtractedText = extractedText,
            OcrLanguage = ocrLanguage,
            OcrConfidence = ocrConfidence,
            AiClassification = aiClassification,
            AiConfidence = aiConfidence,
            Status = status,
            IsDeleted = isDeleted,
            DeletedAt = deletedAt,
            DeletedBy = deletedBy,
            RetentionExpiresAt = retentionExpiresAt,
            Version = version,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }

    /// <summary>
    /// Approves the document, transitioning from PendingReview to Active.
    /// </summary>
    public void Approve()
    {
        if (Status != DocumentStatus.PendingReview)
            throw new InvalidOperationException(
                $"Cannot approve a document with status '{Status}'. Only documents in PendingReview status can be approved.");

        Status = DocumentStatus.Active;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Archives the document, transitioning from Active to Archived.
    /// </summary>
    public void Archive()
    {
        if (Status != DocumentStatus.Active)
            throw new InvalidOperationException(
                $"Cannot archive a document with status '{Status}'. Only Active documents can be archived.");

        Status = DocumentStatus.Archived;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Soft-deletes the document, transitioning from Active to Trashed.
    /// </summary>
    public void SoftDelete(UserId deletedBy)
    {
        if (Status != DocumentStatus.Active)
            throw new InvalidOperationException(
                $"Cannot trash a document with status '{Status}'. Only Active documents can be trashed.");

        Status = DocumentStatus.Trashed;
        IsDeleted = true;
        DeletedAt = DateTime.UtcNow;
        DeletedBy = deletedBy;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Restores the document from trash, transitioning from Trashed to Active.
    /// </summary>
    public void Restore()
    {
        if (Status != DocumentStatus.Trashed)
            throw new InvalidOperationException(
                $"Cannot restore a document with status '{Status}'. Only Trashed documents can be restored.");

        Status = DocumentStatus.Active;
        IsDeleted = false;
        DeletedAt = null;
        DeletedBy = null;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Updates the OCR extraction results.
    /// </summary>
    public void SetOcrResults(string extractedText, OcrLanguage language, decimal confidence)
    {
        if (string.IsNullOrWhiteSpace(extractedText))
            throw new ArgumentException("Extracted text cannot be empty.", nameof(extractedText));

        if (confidence < 0 || confidence > 100)
            throw new ArgumentException("OCR confidence must be between 0 and 100.", nameof(confidence));

        ExtractedText = extractedText;
        OcrLanguage = language;
        OcrConfidence = confidence;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Updates the AI classification results.
    /// </summary>
    public void SetAiClassification(string classification, decimal confidence)
    {
        if (string.IsNullOrWhiteSpace(classification))
            throw new ArgumentException("Classification cannot be empty.", nameof(classification));

        if (confidence < 0 || confidence > 100)
            throw new ArgumentException("AI confidence must be between 0 and 100.", nameof(confidence));

        AiClassification = classification;
        AiConfidence = confidence;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Increments the document version.
    /// </summary>
    public void IncrementVersion()
    {
        Version++;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Updates mutable metadata fields.
    /// </summary>
    public void UpdateMetadata(string title, string? titlePa, string? description, CategoryId? categoryId)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Document title cannot be empty.", nameof(title));

        Title = title.Trim();
        TitlePa = titlePa?.Trim();
        Description = description?.Trim();
        CategoryId = categoryId;
        UpdatedAt = DateTime.UtcNow;
    }
}
