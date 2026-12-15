using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents an immutable audit log entry. Append-only — no update or delete operations.
/// </summary>
public class AuditLog
{
    public int Id { get; private set; }
    public UserId UserId { get; private set; }
    public string Action { get; private set; } = default!;
    public string EntityType { get; private set; } = default!;
    public string EntityId { get; private set; } = default!;
    public string? DetailsJson { get; private set; }
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private AuditLog() { }

    /// <summary>
    /// Creates a new AuditLog entry with domain validation.
    /// </summary>
    public static AuditLog Create(
        UserId userId,
        string action,
        string entityType,
        string entityId,
        string? detailsJson = null,
        string? ipAddress = null,
        string? userAgent = null)
    {
        if (string.IsNullOrWhiteSpace(action))
            throw new ArgumentException("Action cannot be empty.", nameof(action));

        if (string.IsNullOrWhiteSpace(entityType))
            throw new ArgumentException("Entity type cannot be empty.", nameof(entityType));

        if (string.IsNullOrWhiteSpace(entityId))
            throw new ArgumentException("Entity ID cannot be empty.", nameof(entityId));

        return new AuditLog
        {
            Id = 0,
            UserId = userId,
            Action = action.Trim(),
            EntityType = entityType.Trim(),
            EntityId = entityId.Trim(),
            DetailsJson = detailsJson,
            IpAddress = ipAddress?.Trim(),
            UserAgent = userAgent?.Trim(),
            CreatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Reconstitutes an AuditLog from persistence.
    /// </summary>
    public static AuditLog Reconstitute(
        int id, UserId userId, string action, string entityType,
        string entityId, string? detailsJson, string? ipAddress,
        string? userAgent, DateTime createdAt)
    {
        return new AuditLog
        {
            Id = id,
            UserId = userId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            DetailsJson = detailsJson,
            IpAddress = ipAddress,
            UserAgent = userAgent,
            CreatedAt = createdAt
        };
    }
}
