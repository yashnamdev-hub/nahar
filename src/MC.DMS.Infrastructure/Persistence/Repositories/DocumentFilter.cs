namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Filter criteria for querying documents in paginated listings.
/// Non-null properties are combined with AND logic in the WHERE clause.
/// </summary>
public sealed record DocumentFilter
{
    public int? CategoryId { get; init; }
    public string? Status { get; init; }
    public string? SearchText { get; init; }
    public int? ZoneId { get; init; }
    public int? DepartmentId { get; init; }
    public string? FileType { get; init; }
    public DateTime? FromDate { get; init; }
    public DateTime? ToDate { get; init; }
}
