using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a specific version of a document stored in the system.
/// </summary>
public class DocumentVersion
{
    public int Id { get; private set; }
    public DocumentId DocumentId { get; private set; }
    public int VersionNumber { get; private set; }
    public StorageKey StorageKey { get; private set; }
    public long FileSizeBytes { get; private set; }
    public UserId UploadedBy { get; private set; }
    public string? ChangeNotes { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private DocumentVersion() { }

    /// <summary>
    /// Creates a new DocumentVersion with domain validation.
    /// </summary>
    public static DocumentVersion Create(
        DocumentId documentId,
        int versionNumber,
        StorageKey storageKey,
        long fileSizeBytes,
        UserId uploadedBy,
        string? changeNotes = null)
    {
        if (versionNumber <= 0)
            throw new ArgumentException("Version number must be a positive integer.", nameof(versionNumber));

        if (fileSizeBytes <= 0)
            throw new ArgumentException("File size must be greater than zero.", nameof(fileSizeBytes));

        return new DocumentVersion
        {
            Id = 0,
            DocumentId = documentId,
            VersionNumber = versionNumber,
            StorageKey = storageKey,
            FileSizeBytes = fileSizeBytes,
            UploadedBy = uploadedBy,
            ChangeNotes = changeNotes?.Trim(),
            CreatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Reconstitutes a DocumentVersion from persistence.
    /// </summary>
    public static DocumentVersion Reconstitute(
        int id, DocumentId documentId, int versionNumber,
        StorageKey storageKey, long fileSizeBytes, UserId uploadedBy,
        string? changeNotes, DateTime createdAt)
    {
        return new DocumentVersion
        {
            Id = id,
            DocumentId = documentId,
            VersionNumber = versionNumber,
            StorageKey = storageKey,
            FileSizeBytes = fileSizeBytes,
            UploadedBy = uploadedBy,
            ChangeNotes = changeNotes,
            CreatedAt = createdAt
        };
    }
}
