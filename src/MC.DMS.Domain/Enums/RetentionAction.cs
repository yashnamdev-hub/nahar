namespace MC.DMS.Domain.Enums;

/// <summary>
/// Represents the action to take when a document exceeds its retention period.
/// </summary>
public enum RetentionAction
{
    Archive = 1,
    Delete = 2
}
