namespace MC.DMS.Domain.Events;

/// <summary>
/// Raised when a document is rejected during the approval workflow.
/// </summary>
public sealed record DocumentRejectedEvent(
    int DocumentId,
    int RejectedBy,
    int ApprovalRequestId,
    string? Reason,
    DateTime RejectedAt);
