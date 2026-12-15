using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a ward within a zone.
/// </summary>
public class Ward
{
    public WardId Id { get; private set; }
    public ZoneId ZoneId { get; private set; }
    public int WardNumber { get; private set; }
    public string? Name { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private Ward() { }

    /// <summary>
    /// Creates a new Ward with domain validation.
    /// </summary>
    public static Ward Create(ZoneId zoneId, int wardNumber, string? name = null)
    {
        if (wardNumber <= 0)
            throw new ArgumentException("Block number must be a positive integer.", nameof(wardNumber));

        var now = DateTime.UtcNow;

        return new Ward
        {
            Id = 0,
            ZoneId = zoneId,
            WardNumber = wardNumber,
            Name = name?.Trim(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a Ward from persistence.
    /// </summary>
    public static Ward Reconstitute(
        WardId id, ZoneId zoneId, int wardNumber, string? name,
        bool isActive, DateTime createdAt, DateTime updatedAt)
    {
        return new Ward
        {
            Id = id,
            ZoneId = zoneId,
            WardNumber = wardNumber,
            Name = name,
            IsActive = isActive,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Activate()
    {
        IsActive = true;
        UpdatedAt = DateTime.UtcNow;
    }
}
