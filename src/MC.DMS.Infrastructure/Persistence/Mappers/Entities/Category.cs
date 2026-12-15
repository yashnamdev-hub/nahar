namespace MC.DMS.Infrastructure.Persistence.Mappers.Entities;

/// <summary>
/// Placeholder DTO representing a category record from the database.
/// Will be replaced by proper domain entity from MC.DMS.Domain when task 6.4 is completed.
/// </summary>
public sealed record Category
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? NamePa { get; init; }
    public string? Description { get; init; }
    public string ColorCode { get; init; } = "#3B82F6";
    public bool IsActive { get; init; } = true;
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}
