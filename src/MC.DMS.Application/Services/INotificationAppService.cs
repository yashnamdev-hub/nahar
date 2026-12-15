using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for notification delivery history and webhooks.
/// </summary>
public interface INotificationAppService
{
    Task<Result<PagedResult<NotificationLogRecord>>> GetNotificationHistoryAsync(
        int userId, PaginationParams pagination, CancellationToken ct = default);

    Task<Result> ProcessWhatsAppWebhookAsync(
        string rawPayload, string? signature, CancellationToken ct = default);
}

/// <summary>
/// Settings interface for WhatsApp webhook verification.
/// </summary>
public interface IWhatsAppWebhookSettings
{
    string? AppSecret { get; }
}
