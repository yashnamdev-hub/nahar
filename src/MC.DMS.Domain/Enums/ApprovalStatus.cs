namespace MC.DMS.Domain.Enums;

/// <summary>
/// Represents the status of an approval request or workflow step.
/// </summary>
public enum ApprovalStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Escalated = 4
}
