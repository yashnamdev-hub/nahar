namespace MC.DMS.Infrastructure.Persistence.Mappers.Entities;

/// <summary>
/// Lightweight DTO for paginated document listings.
/// Will be replaced by proper domain DTO when task 6.4 is completed.
/// </summary>
public sealed record DocumentSummary
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Filename { get; init; } = string.Empty;
    public string? CategoryName { get; init; }
    public string Status { get; init; } = "pending_review";
    public DateTime CreatedAt { get; init; }
    public string? UploaderName { get; init; }
}
