namespace MC.DMS.Domain.Enums;

/// <summary>
/// Represents the lifecycle status of a document in the DMS.
/// </summary>
public enum DocumentStatus
{
    PendingReview = 1,
    Active = 2,
    Archived = 3,
    Trashed = 4,
    PendingAgencyChecker = 5,
    UnderAgencyCheckerReview = 6,
    AgencyApproved = 7,
    AgencyRejected = 8
}

