namespace MC.DMS.Domain.Enums;

/// <summary>
/// Represents the delivery status of a notification message.
/// </summary>
public enum DeliveryStatus
{
    Queued = 1,
    Sent = 2,
    Delivered = 3,
    Failed = 4
}
