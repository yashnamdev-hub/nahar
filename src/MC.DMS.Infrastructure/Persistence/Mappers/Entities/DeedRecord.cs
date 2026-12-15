namespace MC.DMS.Infrastructure.Persistence.Mappers.Entities;

/// <summary>
/// Placeholder DTO representing a deed record from the database.
/// Will be replaced by proper domain entity from MC.DMS.Domain when task 6.4 is completed.
/// </summary>
public sealed record DeedRecord
{
    public Guid Id { get; init; }
    public string DeedNumber { get; init; } = string.Empty;
    public string GrantorName { get; init; } = string.Empty;
    public string GranteeName { get; init; } = string.Empty;
    public DateOnly RecordedDate { get; init; }
    public string? BookNumber { get; init; }
    public string? PageNumber { get; init; }
    public string? PropertyDescription { get; init; }
    public Guid? ZoneId { get; init; }
    public Guid? WardId { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}
