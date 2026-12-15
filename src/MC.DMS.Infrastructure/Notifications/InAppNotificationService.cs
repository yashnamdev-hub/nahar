using Microsoft.AspNetCore.SignalR;
using Serilog;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Sends real-time in-app notifications via SignalR hub.
/// Messages are pushed to connected clients based on user ID.
/// </summary>
public sealed class InAppNotificationService
{
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly ILogger _logger;

    public InAppNotificationService(
        IHubContext<NotificationHub> hubContext,
        ILogger logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    /// <summary>
    /// Sends an in-app notification to a specific user via their SignalR connection.
    /// </summary>
    public async Task<InAppSendResult> SendMessageAsync(
        int userId,
        string templateName,
        IDictionary<string, string> templateParams,
        CancellationToken ct = default)
    {
        try
        {
            var notification = new InAppNotificationPayload
            {
                Id = Guid.NewGuid(),
                TemplateName = templateName,
                Title = BuildTitle(templateName),
                Message = BuildMessage(templateName, templateParams),
                Params = templateParams,
                Timestamp = DateTimeOffset.UtcNow
            };

            await _hubContext.Clients
                .User(userId.ToString())
                .SendAsync("ReceiveNotification", notification, ct);

            _logger.Information(
                "In-app notification sent to user {UserId}, Template: {Template}",
                userId, templateName);

            return new InAppSendResult(true, notification.Id.ToString(), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Error(ex, "Failed to send in-app notification to user {UserId}", userId);
            return new InAppSendResult(false, null, ex.Message);
        }
    }

    private static string BuildTitle(string templateName)
    {
        return templateName switch
        {
            "approval_request" => "Approval Required",
            "approval_approved" => "Document Approved",
            "approval_rejected" => "Document Returned",
            "document_uploaded" => "New Document",
            "account_locked" => "Account Locked",
            "sla_escalation" => "Deadline Escalation",
            _ => "Notification"
        };
    }

    private static string BuildMessage(string templateName, IDictionary<string, string> templateParams)
    {
        templateParams.TryGetValue("document_title", out var docTitle);
        templateParams.TryGetValue("user_name", out var userName);

        return templateName switch
        {
            "approval_request" => $"Document \"{docTitle ?? "Unknown"}\" requires your approval.",
            "approval_approved" => $"Your document \"{docTitle ?? "Unknown"}\" has been approved.",
            "approval_rejected" => $"Your document \"{docTitle ?? "Unknown"}\" was returned for revision.",
            "document_uploaded" => $"New document \"{docTitle ?? "Unknown"}\" uploaded by {userName ?? "a user"}.",
            "account_locked" => $"Account for {userName ?? "a user"} has been locked due to failed login attempts.",
            "sla_escalation" => $"Approval for \"{docTitle ?? "Unknown"}\" has been escalated past SLA deadline.",
            _ => string.Join(", ", templateParams.Select(kvp => $"{kvp.Key}: {kvp.Value}"))
        };
    }
}

/// <summary>
/// Payload sent to clients via SignalR.
/// </summary>
public sealed class InAppNotificationPayload
{
    public Guid Id { get; init; }
    public string TemplateName { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public IDictionary<string, string> Params { get; init; } = new Dictionary<string, string>();
    public DateTimeOffset Timestamp { get; init; }
}

/// <summary>
/// Result of an in-app notification send operation.
/// </summary>
public sealed record InAppSendResult(bool IsSuccess, string? NotificationId, string? ErrorMessage);
