namespace MC.DMS.Domain.Events;

/// <summary>
/// Raised when a document is soft-deleted (moved to trash).
/// </summary>
public sealed record DocumentDeletedEvent(
    int DocumentId,
    int DeletedBy,
    DateTime DeletedAt);
