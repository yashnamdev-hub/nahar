namespace MC.DMS.Infrastructure.Persistence.Mappers.Entities;

/// <summary>
/// Placeholder DTO representing a document record from the database.
/// Will be replaced by proper domain entity from MC.DMS.Domain when task 6.4 is completed.
/// </summary>
public sealed record Document
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? TitlePa { get; init; }
    public string Filename { get; init; } = string.Empty;
    public string FileExtension { get; init; } = string.Empty;
    public long FileSizeBytes { get; init; }
    public string MimeType { get; init; } = string.Empty;
    public string StorageKey { get; init; } = string.Empty;
    public string EncryptionKeyId { get; init; } = string.Empty;
    public Guid? CategoryId { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid ZoneId { get; init; }
    public Guid? WardId { get; init; }
    public Guid UploadedBy { get; init; }
    public string? Description { get; init; }
    public string? ExtractedText { get; init; }
    public string? OcrLanguage { get; init; }
    public decimal? OcrConfidence { get; init; }
    public string? AiClassification { get; init; }
    public decimal? AiConfidence { get; init; }
    public string Status { get; init; } = "pending_review";
    public bool IsDeleted { get; init; }
    public DateTime? DeletedAt { get; init; }
    public Guid? DeletedBy { get; init; }
    public DateTime? RetentionExpiresAt { get; init; }
    public int Version { get; init; } = 1;
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}
