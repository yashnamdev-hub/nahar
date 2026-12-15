namespace MC.DMS.Domain.Events;

/// <summary>
/// Raised when a new document is successfully uploaded and persisted.
/// </summary>
public sealed record DocumentUploadedEvent(
    int DocumentId,
    string StorageKey,
    int UploadedBy,
    string Filename,
    int DepartmentId,
    int ZoneId,
    DateTime UploadedAt,
    bool DoOcr);
