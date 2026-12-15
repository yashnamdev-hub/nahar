namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Filter criteria for querying users in paginated listings.
/// Non-null properties are combined with AND logic in the WHERE clause.
/// Used by Zonal_Admin for zone-scoped filtering.
/// </summary>
public sealed record UserFilter
{
    public int? ZoneId { get; init; }
    public int? DepartmentId { get; init; }
    public int? RoleId { get; init; }
    public bool? IsActive { get; init; }
    public string? SearchText { get; init; }
}
