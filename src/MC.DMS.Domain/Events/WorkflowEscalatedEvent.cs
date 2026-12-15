namespace MC.DMS.Domain.Events;

/// <summary>
/// Raised when an approval workflow step is escalated because the SLA deadline was exceeded.
/// </summary>
public sealed record WorkflowEscalatedEvent(
    int ApprovalRequestId,
    int DocumentId,
    int EscalatedFromStep,
    int EscalatedToStep,
    DateTime EscalatedAt);
