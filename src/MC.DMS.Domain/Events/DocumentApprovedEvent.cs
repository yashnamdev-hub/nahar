namespace MC.DMS.Domain.Events;

/// <summary>
/// Raised when a document passes all approval workflow steps.
/// </summary>
public sealed record DocumentApprovedEvent(
    int DocumentId,
    int ApprovedBy,
    int ApprovalRequestId,
    DateTime ApprovedAt);
