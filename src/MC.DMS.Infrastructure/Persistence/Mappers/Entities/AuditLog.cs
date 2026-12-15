namespace MC.DMS.Infrastructure.Persistence.Mappers.Entities;

/// <summary>
/// Placeholder DTO representing an audit log record from the database.
/// Will be replaced by proper domain entity from MC.DMS.Domain when task 6.4 is completed.
/// </summary>
public sealed record AuditLog
{
    public Guid Id { get; init; }
    public Guid? UserId { get; init; }
    public string Action { get; init; } = string.Empty;
    public string EntityType { get; init; } = string.Empty;
    public Guid? EntityId { get; init; }
    public string Details { get; init; } = "{}";
    public string? IpAddress { get; init; }
    public string? UserAgent { get; init; }
    public DateTime CreatedAt { get; init; }
}
