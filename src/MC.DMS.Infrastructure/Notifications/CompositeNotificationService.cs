using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Composite notification service implementing INotificationService.
/// Coordinates between WhatsApp, Email, and In-App channels with retry logic.
/// 
/// Delivery backends:
/// - WhatsApp: Uses MaytapiWhatsAppService (Maytapi API) with up to 3 retries + email fallback
/// - Email: Uses DirectEmailService (EmailSettings/Gmail SMTP)
/// - In-App: Uses InAppNotificationService (SignalR, fire-and-forget)
/// </summary>
public sealed class CompositeNotificationService : INotificationService
{
    private readonly WhatsAppNotificationService _whatsApp;
    private readonly EmailNotificationService _email;
    private readonly MaytapiWhatsAppService _maytapiWhatsApp;
    private readonly DirectEmailService _directEmail;
    private readonly InAppNotificationService _inApp;
    private readonly INotificationLogRepository _logRepository;
    private readonly IUserRepository _userRepository;
    private readonly ILogger _logger;
    private readonly IConfiguration _configuration;

    private const int MaxWhatsAppRetries = 3;
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10)
    ];

    public CompositeNotificationService(
        WhatsAppNotificationService whatsApp,
        EmailNotificationService email,
        MaytapiWhatsAppService maytapiWhatsApp,
        DirectEmailService directEmail,
        InAppNotificationService inApp,
        INotificationLogRepository logRepository,
        IUserRepository userRepository,
        ILogger logger,
        IConfiguration configuration)
    {
        _whatsApp = whatsApp;
        _email = email;
        _maytapiWhatsApp = maytapiWhatsApp;
        _directEmail = directEmail;
        _inApp = inApp;
        _logRepository = logRepository;
        _userRepository = userRepository;
        _logger = logger;
        _configuration = configuration;
    }

    /// <summary>
    /// Sends a notification via the specified channel.
    /// Channels: "whatsapp", "email", "inapp".
    /// WhatsApp channel includes retry logic (3 retries + email fallback).
    /// </summary>
    public async Task<NotificationResult> SendAsync(
        int userId,
        string channel,
        string templateName,
        IDictionary<string, string> templateParams,
        CancellationToken ct = default)
    {
        // Dev mode: log OTP to console and skip actual delivery
        var devMode = _configuration.GetValue<bool>("Notifications:DevMode", false);
        if (devMode)
        {
            var messageContent = string.Join("; ", templateParams.Select(kvp => $"{kvp.Key}={kvp.Value}"));
            _logger.Information("══════════════════════════════════════════════════════════");
            _logger.Information("  [DEV MODE] Notification for user {UserId}", userId);
            _logger.Information("  Channel: {Channel} | Template: {Template}", channel, templateName);
            _logger.Information("  Content: {Content}", messageContent);
            _logger.Information("══════════════════════════════════════════════════════════");

            // Log to DB with "sent" status
            await _logRepository.InsertAsync(userId, channel, templateName, messageContent, "sent", null, ct);

            return new NotificationResult(true, "dev-mode", null);
        }

        var user = await _userRepository.GetByIdAsync(userId, ct);
        if (user is null)
        {
            _logger.Warning("Cannot send notification: user {UserId} not found", userId);
            return new NotificationResult(false, null, "User not found");
        }

        return channel.ToLowerInvariant() switch
        {
            "whatsapp" => await SendViaWhatsAppWithRetryAsync(userId, user, templateName, templateParams, ct),
            "email" => await SendViaEmailAsync(userId, user.Email, templateName, templateParams, ct),
            "inapp" => await SendViaInAppAsync(userId, templateName, templateParams, ct),
            _ => new NotificationResult(false, null, $"Unknown channel: {channel}")
        };
    }

    /// <summary>
    /// Sends a direct text message to a recipient mobile number via WhatsApp.
    /// </summary>
    public async Task<NotificationResult> SendDirectAsync(
        string recipientPhone,
        string message,
        CancellationToken ct = default)
    {
        var devMode = _configuration.GetValue<bool>("Notifications:DevMode", false);
        if (devMode)
        {
            _logger.Information("[DEV MODE] Direct WhatsApp to {Phone}: {Message}", recipientPhone, message);
            return new NotificationResult(true, "dev-mode", null);
        }

        try
        {
            var sent = await _maytapiWhatsApp.SendWhatsAppMessageAsync(recipientPhone, message);
            if (sent)
            {
                _logger.Information("Direct WhatsApp sent successfully to {Phone}", recipientPhone);
                return new NotificationResult(true, "maytapi", null);
            }

            _logger.Warning("Direct WhatsApp delivery failed for recipient {Phone}", recipientPhone);
            return new NotificationResult(false, null, "Failed to send WhatsApp message via provider.");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Exception while sending direct WhatsApp message to {Phone}", recipientPhone);
            return new NotificationResult(false, null, ex.Message);
        }
    }

    /// <summary>
    /// Sends WhatsApp message via Maytapi with up to 3 retries and exponential backoff.
    /// On final failure, falls back to email delivery.
    /// </summary>
    private async Task<NotificationResult> SendViaWhatsAppWithRetryAsync(
        int userId,
        UserRecord user,
        string templateName,
        IDictionary<string, string> templateParams,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(user.WhatsappNumber))
        {
            _logger.Warning("User {UserId} has no WhatsApp number, falling back to email", userId);
            return await SendViaEmailAsync(userId, user.Email, templateName, templateParams, ct);
        }

        // Build message text from template params
        var messageText = BuildMessageText(templateName, templateParams);

        // Log the notification attempt
        var logId = await _logRepository.InsertAsync(
            userId, "whatsapp", templateName,
            string.Join("; ", templateParams.Select(kvp => $"{kvp.Key}={kvp.Value}")),
            "queued", null, ct);

        string? lastError = null;

        // Attempt WhatsApp delivery via Maytapi with retries
        for (int attempt = 0; attempt <= MaxWhatsAppRetries; attempt++)
        {
            if (attempt > 0)
            {
                var delay = RetryDelays[Math.Min(attempt - 1, RetryDelays.Length - 1)];
                _logger.Information(
                    "WhatsApp retry {Attempt}/{Max} for user {UserId}, waiting {Delay}ms",
                    attempt, MaxWhatsAppRetries, userId, delay.TotalMilliseconds);

                await Task.Delay(delay, ct);
                await _logRepository.IncrementRetryCountAsync(logId, ct);
            }

            var sent = await _maytapiWhatsApp.SendWhatsAppMessageAsync(user.WhatsappNumber, messageText);

            if (sent)
            {
                await _logRepository.UpdateDeliveryStatusAsync(logId, "delivered", DateTime.UtcNow, ct);
                return new NotificationResult(true, "maytapi", null);
            }

            lastError = "Maytapi API call failed";
        }

        // All WhatsApp retries exhausted — fall back to email
        _logger.Warning(
            "WhatsApp delivery failed after {MaxRetries} retries for user {UserId}. Falling back to email. Last error: {Error}",
            MaxWhatsAppRetries, userId, lastError);

        await _logRepository.UpdateDeliveryStatusAsync(logId, "failed", null, ct);

        // Fallback to email
        return await SendViaEmailAsync(userId, user.Email, templateName, templateParams, ct);
    }

    private async Task<NotificationResult> SendViaEmailAsync(
        int userId,
        string recipientEmail,
        string templateName,
        IDictionary<string, string> templateParams,
        CancellationToken ct)
    {
        var logId = await _logRepository.InsertAsync(
            userId, "email", templateName,
            string.Join("; ", templateParams.Select(kvp => $"{kvp.Key}={kvp.Value}")),
            "queued", null, ct);

        // Build email subject and HTML body from template
        var subject = BuildEmailSubject(templateName);
        var body = BuildEmailBody(templateName, templateParams);

        var response = await _directEmail.SendEmailAsync(recipientEmail, subject, body);

        if (response.Status == 200)
        {
            await _logRepository.UpdateDeliveryStatusAsync(logId, "delivered", DateTime.UtcNow, ct);
            return new NotificationResult(true, null, null);
        }

        await _logRepository.UpdateDeliveryStatusAsync(logId, "failed", null, ct);
        _logger.Warning("Email delivery failed for user {UserId}: {Error}", userId, response.Message);
        return new NotificationResult(false, null, response.Message);
    }

    private async Task<NotificationResult> SendViaInAppAsync(
        int userId,
        string templateName,
        IDictionary<string, string> templateParams,
        CancellationToken ct)
    {
        var logId = await _logRepository.InsertAsync(
            userId, "inapp", templateName,
            string.Join("; ", templateParams.Select(kvp => $"{kvp.Key}={kvp.Value}")),
            "queued", null, ct);

        var result = await _inApp.SendMessageAsync(userId, templateName, templateParams, ct);

        if (result.IsSuccess)
        {
            await _logRepository.UpdateDeliveryStatusAsync(logId, "delivered", DateTime.UtcNow, ct);
            return new NotificationResult(true, result.NotificationId, null);
        }

        await _logRepository.UpdateDeliveryStatusAsync(logId, "failed", null, ct);
        return new NotificationResult(false, null, result.ErrorMessage);
    }

    /// <summary>
    /// Builds a plain-text message from template name and params for WhatsApp delivery.
    /// </summary>
    private static string BuildMessageText(string templateName, IDictionary<string, string> templateParams)
    {
        if (templateName == "2fa_verification" && templateParams.TryGetValue("code", out var code))
        {
            return $"Your Nahar Developers DMS verification code is: {code}. Valid for 5 minutes. Do not share this code.";
        }

        if (templateName == "password_reset" && templateParams.TryGetValue("code", out var resetCode))
        {
            return $"Your Nahar Developers DMS password reset code is: {resetCode}. Valid for 10 minutes. Do not share this code.";
        }

        if (templateName == "password_reset_success")
        {
            return "Your Nahar Developers DMS password has been successfully reset. If you did not initiate this change, contact administrator immediately.";
        }

        if (templateName == "approval_request" || templateName == "approval_request_assigned")
        {
            var title = templateParams.TryGetValue("documentTitle", out var t) ? t : "Document";
            var docId = templateParams.TryGetValue("documentId", out var d) ? d : "";
            var reqId = templateParams.TryGetValue("approvalRequestId", out var r) ? r : "";
            var dept = templateParams.TryGetValue("department", out var dep) ? dep : "Document Records";
            var submittedBy = templateParams.TryGetValue("submittedBy", out var s) ? s : "DMS Officer";

            return $"🏢 *NAHAR DEVELOPERS DMS — APPROVAL REQUIRED*\n━━━━━━━━━━━━━━━━━━━━\n📄 *Document:* {title}\n📑 *Doc ID:* #{docId}\n🏢 *Department:* {dept}\n👤 *Submitted By:* {submittedBy}\n⏰ *Time:* {DateTime.UtcNow.AddHours(5).AddMinutes(30):dd-MMM-yyyy hh:mm tt}\n\n👉 *Review & Approve:* https://mcdms.atishay.com/workflow/department-checker?docId={docId}&reqId={reqId}";
        }

        // Generic message for other templates
        var paramsList = string.Join(", ", templateParams.Select(kvp => $"{kvp.Key}: {kvp.Value}"));
        return $"Nahar Developers DMS - {templateName}: {paramsList}";
    }

    /// <summary>
    /// Builds email subject from template name.
    /// </summary>
    private static string BuildEmailSubject(string templateName)
    {
        return templateName switch
        {
            "2fa_verification" => "Nahar Developers DMS - Verification Code",
            "password_reset" => "Nahar Developers DMS - Password Reset Code",
            "password_reset_success" => "Nahar Developers DMS - Password Reset Successful",
            "approval_request" => "Nahar DMS - Document Requires Your Approval",
            "approval_approved" => "Nahar DMS - Your Document Has Been Approved",
            "approval_rejected" => "Nahar DMS - Document Returned for Revision",
            "document_uploaded" => "Nahar DMS - New Document Uploaded",
            "account_locked" => "Nahar DMS - Account Locked Alert",
            "sla_escalation" => "Nahar DMS - Approval Deadline Escalation",
            "credential_delivery" => "Nahar DMS - Your Account Credentials",
            _ => $"Nahar Developers DMS - {templateName}"
        };
    }

    /// <summary>
    /// Builds HTML email body from template name and params.
    /// </summary>
    private static string BuildEmailBody(string templateName, IDictionary<string, string> templateParams)
    {
        if (templateName == "2fa_verification" && templateParams.TryGetValue("code", out var code))
        {
            return $"""
                <html>
                <body style="font-family: Arial, sans-serif; padding: 20px;">
                    <h2 style="color: #1a237e;">Nahar Developers DMS</h2>
                    <p>Your verification code is:</p>
                    <h1 style="color: #1a237e; letter-spacing: 8px; font-size: 36px;">{code}</h1>
                    <p>This code is valid for <strong>5 minutes</strong>.</p>
                    <p style="color: #666;">If you did not request this code, please ignore this email.</p>
                    <hr style="border: none; border-top: 1px solid #eee; margin-top: 20px;" />
                    <p style="font-size: 12px; color: #999;">Nahar Developers - Document Management System</p>
                </body>
                </html>
                """;
        }

        if (templateName == "password_reset" && templateParams.TryGetValue("code", out var resetCode))
        {
            return $"""
                <html>
                <body style="font-family: Arial, sans-serif; padding: 20px;">
                    <h2 style="color: #1a237e;">Nahar Developers DMS</h2>
                    <p>You requested a password reset. Your verification code is:</p>
                    <h1 style="color: #d32f2f; letter-spacing: 8px; font-size: 36px;">{resetCode}</h1>
                    <p>This code is valid for <strong>10 minutes</strong>. Maximum 3 verification attempts allowed.</p>
                    <p style="color: #666;">If you did not request a password reset, please secure your account or contact administration.</p>
                    <hr style="border: none; border-top: 1px solid #eee; margin-top: 20px;" />
                    <p style="font-size: 12px; color: #999;">Nahar Developers - Document Management System</p>
                </body>
                </html>
                """;
        }

        if (templateName == "password_reset_success")
        {
            return """
                <html>
                <body style="font-family: Arial, sans-serif; padding: 20px;">
                    <h2 style="color: #2e7d32;">Nahar Developers DMS</h2>
                    <p><strong>Password Reset Successful</strong></p>
                    <p>Your account password has been updated successfully.</p>
                    <p style="color: #666;">If you did not perform this action, please contact your system administrator immediately.</p>
                    <hr style="border: none; border-top: 1px solid #eee; margin-top: 20px;" />
                    <p style="font-size: 12px; color: #999;">Nahar Developers - Document Management System</p>
                </body>
                </html>
                """;
        }

        // Generic HTML body for other templates
        var paramsList = string.Join("", templateParams.Select(kvp =>
            $"<p><strong>{kvp.Key}:</strong> {kvp.Value}</p>"));

        return $"""
            <html>
            <body style="font-family: Arial, sans-serif; padding: 20px;">
                <h2 style="color: #1a237e;">Nahar Developers DMS</h2>
                <p>Notification: <strong>{templateName}</strong></p>
                {paramsList}
                <hr style="border: none; border-top: 1px solid #eee; margin-top: 20px;" />
                <p style="font-size: 12px; color: #999;">Nahar Developers - Document Management System</p>
            </body>
            </html>
            """;
    }
}
