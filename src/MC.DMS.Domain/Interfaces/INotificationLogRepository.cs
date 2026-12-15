using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for notification log records.
/// </summary>
public interface INotificationLogRepository
{
    Task<int> InsertAsync(
        int userId,
        string channel,
        string templateName,
        string messageContent,
        string deliveryStatus,
        string? externalMessageId,
        CancellationToken ct = default);

    Task<bool> UpdateDeliveryStatusAsync(int id, string deliveryStatus, DateTime? deliveredAt, CancellationToken ct = default);

    Task<bool> IncrementRetryCountAsync(int id, CancellationToken ct = default);

    Task<PagedResult<NotificationLogRecord>> GetByUserAsync(int userId, PaginationParams pagination, CancellationToken ct = default);
}

/// <summary>
/// Lightweight notification log record returned from the repository layer.
/// </summary>
public sealed record NotificationLogRecord
{
    public int Id { get; init; }
    public int UserId { get; init; }
    public string Channel { get; init; } = string.Empty;
    public string TemplateName { get; init; } = string.Empty;
    public string MessageContent { get; init; } = string.Empty;
    public string DeliveryStatus { get; init; } = string.Empty;
    public int RetryCount { get; init; }
    public string? ExternalMessageId { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? DeliveredAt { get; init; }
}
