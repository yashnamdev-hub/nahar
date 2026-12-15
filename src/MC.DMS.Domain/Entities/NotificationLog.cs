using MC.DMS.Domain.Enums;
using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a notification delivery log entry.
/// </summary>
public class NotificationLog
{
    public int Id { get; private set; }
    public UserId UserId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public string TemplateName { get; private set; } = default!;
    public string MessageContent { get; private set; } = default!;
    public DeliveryStatus DeliveryStatus { get; private set; }
    public int RetryCount { get; private set; }
    public string? ExternalMessageId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? DeliveredAt { get; private set; }

    private NotificationLog() { }

    /// <summary>
    /// Creates a new NotificationLog entry with domain validation.
    /// </summary>
    public static NotificationLog Create(
        UserId userId,
        NotificationChannel channel,
        string templateName,
        string messageContent)
    {
        if (string.IsNullOrWhiteSpace(templateName))
            throw new ArgumentException("Template name cannot be empty.", nameof(templateName));

        if (string.IsNullOrWhiteSpace(messageContent))
            throw new ArgumentException("Message content cannot be empty.", nameof(messageContent));

        return new NotificationLog
        {
            Id = 0,
            UserId = userId,
            Channel = channel,
            TemplateName = templateName.Trim(),
            MessageContent = messageContent.Trim(),
            DeliveryStatus = DeliveryStatus.Queued,
            RetryCount = 0,
            ExternalMessageId = null,
            CreatedAt = DateTime.UtcNow,
            DeliveredAt = null
        };
    }

    /// <summary>
    /// Reconstitutes a NotificationLog from persistence.
    /// </summary>
    public static NotificationLog Reconstitute(
        int id, UserId userId, NotificationChannel channel, string templateName,
        string messageContent, DeliveryStatus deliveryStatus, int retryCount,
        string? externalMessageId, DateTime createdAt, DateTime? deliveredAt)
    {
        return new NotificationLog
        {
            Id = id,
            UserId = userId,
            Channel = channel,
            TemplateName = templateName,
            MessageContent = messageContent,
            DeliveryStatus = deliveryStatus,
            RetryCount = retryCount,
            ExternalMessageId = externalMessageId,
            CreatedAt = createdAt,
            DeliveredAt = deliveredAt
        };
    }

    /// <summary>
    /// Marks the notification as sent.
    /// </summary>
    public void MarkSent(string? externalMessageId = null)
    {
        DeliveryStatus = DeliveryStatus.Sent;
        ExternalMessageId = externalMessageId;
    }

    /// <summary>
    /// Marks the notification as delivered.
    /// </summary>
    public void MarkDelivered()
    {
        DeliveryStatus = DeliveryStatus.Delivered;
        DeliveredAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks the notification as failed and increments retry count.
    /// </summary>
    public void MarkFailed()
    {
        DeliveryStatus = DeliveryStatus.Failed;
        RetryCount++;
    }

    /// <summary>
    /// Requeues the notification for retry.
    /// </summary>
    public void Requeue()
    {
        DeliveryStatus = DeliveryStatus.Queued;
    }
}
