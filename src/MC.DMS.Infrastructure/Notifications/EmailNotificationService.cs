using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Sends notifications via SMTP email.
/// Supports template-based messages and 2FA code delivery.
/// </summary>
public sealed class EmailNotificationService : IDisposable
{
    private readonly SmtpClient _smtpClient;
    private readonly string _fromAddress;
    private readonly string _fromName;
    private readonly ILogger _logger;

    public EmailNotificationService(IConfiguration configuration, ILogger logger)
    {
        _logger = logger;

        var host = configuration["Smtp:Host"]
            ?? throw new InvalidOperationException("Smtp:Host configuration is required.");
        var port = int.Parse(configuration["Smtp:Port"] ?? "587");
        var username = configuration["Smtp:Username"] ?? string.Empty;
        var password = configuration["Smtp:Password"] ?? string.Empty;
        var enableSsl = bool.Parse(configuration["Smtp:EnableSsl"] ?? "true");

        _fromAddress = configuration["Smtp:FromAddress"]
            ?? throw new InvalidOperationException("Smtp:FromAddress configuration is required.");
        _fromName = configuration["Smtp:FromName"] ?? "Nahar Developers DMS";

        _smtpClient = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 30000 // 30 seconds
        };

        if (!string.IsNullOrEmpty(username))
        {
            _smtpClient.Credentials = new NetworkCredential(username, password);
        }
    }

    /// <summary>
    /// Sends an email notification using template parameters to build the message body.
    /// </summary>
    public async Task<EmailSendResult> SendMessageAsync(
        string recipientEmail,
        string templateName,
        IDictionary<string, string> templateParams,
        CancellationToken ct = default)
    {
        var subject = BuildSubject(templateName, templateParams);
        var body = BuildBody(templateName, templateParams);

        return await SendEmailAsync(recipientEmail, subject, body, isHtml: true, ct);
    }

    /// <summary>
    /// Sends a 2FA verification code via email.
    /// </summary>
    public async Task<EmailSendResult> Send2FACodeAsync(
        string recipientEmail,
        string code,
        CancellationToken ct = default)
    {
        const string subject = "Nahar Developers DMS - Verification Code";
        var body = $"""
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

        return await SendEmailAsync(recipientEmail, subject, body, isHtml: true, ct);
    }

    private async Task<EmailSendResult> SendEmailAsync(
        string recipientEmail,
        string subject,
        string body,
        bool isHtml,
        CancellationToken ct)
    {
        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(_fromAddress, _fromName),
                Subject = subject,
                Body = body,
                IsBodyHtml = isHtml
            };
            message.To.Add(new MailAddress(recipientEmail));

            await _smtpClient.SendMailAsync(message, ct);

            _logger.Information(
                "Email sent successfully to {Recipient}, Subject: {Subject}",
                MaskEmail(recipientEmail), subject);

            return new EmailSendResult(true, null);
        }
        catch (SmtpException ex)
        {
            _logger.Error(ex, "SMTP error sending email to {Recipient}", MaskEmail(recipientEmail));
            return new EmailSendResult(false, $"SMTP error: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Error(ex, "Unexpected error sending email to {Recipient}", MaskEmail(recipientEmail));
            return new EmailSendResult(false, $"Error: {ex.Message}");
        }
    }

    private static string BuildSubject(string templateName, IDictionary<string, string> templateParams)
    {
        return templateName switch
        {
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

    private static string BuildBody(string templateName, IDictionary<string, string> templateParams)
    {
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

    private static string MaskEmail(string email)
    {
        var atIndex = email.IndexOf('@');
        if (atIndex <= 2)
            return $"**@{email[(atIndex + 1)..]}";
        return $"{email[..2]}***@{email[(atIndex + 1)..]}";
    }

    public void Dispose()
    {
        _smtpClient.Dispose();
    }
}

/// <summary>
/// Result of an email send operation.
/// </summary>
public sealed record EmailSendResult(bool IsSuccess, string? ErrorMessage);
