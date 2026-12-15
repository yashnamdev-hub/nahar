namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Service contract for sending notifications via WhatsApp, email, or in-app channels.
/// </summary>
public interface INotificationService
{
    /// <summary>
    /// Sends a notification to a user via the specified channel.
    /// </summary>
    Task<NotificationResult> SendAsync(
        int userId,
        string channel,
        string templateName,
        IDictionary<string, string> templateParams,
        CancellationToken ct = default);

    /// <summary>
    /// Sends a direct message to a recipient phone number via WhatsApp.
    /// </summary>
    Task<NotificationResult> SendDirectAsync(
        string recipientPhone,
        string message,
        CancellationToken ct = default);
}

/// <summary>
/// Result of a notification send operation.
/// </summary>
public sealed record NotificationResult(
    bool IsSuccess,
    string? ExternalMessageId,
    string? ErrorMessage);
