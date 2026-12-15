using MC.DMS.Domain.Interfaces;
using Serilog;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Delivers 2FA verification codes via WhatsApp or email channels.
/// Implements retry logic: attempts WhatsApp first, falls back to email on failure.
/// Satisfies Requirements 2.1 and 15.3.
/// </summary>
public sealed class TwoFactorNotificationService
{
    private readonly WhatsAppNotificationService _whatsApp;
    private readonly EmailNotificationService _email;
    private readonly IUserRepository _userRepository;
    private readonly INotificationLogRepository _logRepository;
    private readonly ILogger _logger;

    private const int MaxWhatsAppRetries = 3;

    public TwoFactorNotificationService(
        WhatsAppNotificationService whatsApp,
        EmailNotificationService email,
        IUserRepository userRepository,
        INotificationLogRepository logRepository,
        ILogger logger)
    {
        _whatsApp = whatsApp;
        _email = email;
        _userRepository = userRepository;
        _logRepository = logRepository;
        _logger = logger;
    }

    /// <summary>
    /// Sends a 2FA code to the user's preferred channel (WhatsApp or email).
    /// Falls back to email if WhatsApp delivery fails.
    /// </summary>
    public async Task<TwoFactorDeliveryResult> SendCodeAsync(
        int userId,
        string code,
        TwoFactorChannel preferredChannel,
        CancellationToken ct = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, ct);
        if (user is null)
        {
            return new TwoFactorDeliveryResult(false, TwoFactorChannel.Email, "User not found");
        }

        if (preferredChannel == TwoFactorChannel.WhatsApp && !string.IsNullOrEmpty(user.WhatsappNumber))
        {
            var whatsAppResult = await Send2FAViaWhatsAppAsync(userId, user.WhatsappNumber, code, ct);
            if (whatsAppResult.IsSuccess)
            {
                return new TwoFactorDeliveryResult(true, TwoFactorChannel.WhatsApp, null);
            }

            // WhatsApp failed — fall back to email
            _logger.Warning(
                "2FA WhatsApp delivery failed for user {UserId}, falling back to email",
                userId);
        }

        // Send via email (either as primary channel or fallback)
        var emailResult = await Send2FAViaEmailAsync(userId, user.Email, code, ct);
        return new TwoFactorDeliveryResult(emailResult.IsSuccess, TwoFactorChannel.Email, emailResult.ErrorMessage);
    }

    private async Task<EmailSendResult> Send2FAViaWhatsAppAsync(
        int userId,
        string whatsappNumber,
        string code,
        CancellationToken ct)
    {
        var logId = await _logRepository.InsertAsync(
            userId, "whatsapp", "2fa_code", $"2FA code delivery", "pending", null, ct);

        for (int attempt = 0; attempt <= MaxWhatsAppRetries; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
                await _logRepository.IncrementRetryCountAsync(logId, ct);
            }

            var result = await _whatsApp.Send2FACodeAsync(whatsappNumber, code, ct);
            if (result.IsSuccess)
            {
                await _logRepository.UpdateDeliveryStatusAsync(logId, "delivered", DateTime.UtcNow, ct);
                return new EmailSendResult(true, null);
            }
        }

        await _logRepository.UpdateDeliveryStatusAsync(logId, "failed", null, ct);
        return new EmailSendResult(false, "WhatsApp 2FA delivery failed after retries");
    }

    private async Task<EmailSendResult> Send2FAViaEmailAsync(
        int userId,
        string email,
        string code,
        CancellationToken ct)
    {
        var logId = await _logRepository.InsertAsync(
            userId, "email", "2fa_code", $"2FA code delivery", "pending", null, ct);

        var result = await _email.Send2FACodeAsync(email, code, ct);

        var status = result.IsSuccess ? "delivered" : "failed";
        var deliveredAt = result.IsSuccess ? DateTime.UtcNow : (DateTime?)null;
        await _logRepository.UpdateDeliveryStatusAsync(logId, status, deliveredAt, ct);

        return result;
    }
}

/// <summary>
/// Channel preference for 2FA code delivery.
/// </summary>
public enum TwoFactorChannel
{
    Email,
    WhatsApp
}

/// <summary>
/// Result of a 2FA code delivery attempt.
/// </summary>
public sealed record TwoFactorDeliveryResult(
    bool IsSuccess,
    TwoFactorChannel ActualChannel,
    string? ErrorMessage);
