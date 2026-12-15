using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a geographic zone in the MC Ludhiana system.
/// </summary>
public class Zone
{
    public ZoneId Id { get; private set; }
    public string Name { get; private set; } = default!;
    public string Code { get; private set; } = default!;
    public string? Description { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private Zone() { }

    /// <summary>
    /// Creates a new Zone with domain validation.
    /// </summary>
    public static Zone Create(string name, string code, string? description = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Zone name cannot be empty.", nameof(name));

        if (name.Length > 100)
            throw new ArgumentException("Zone name cannot exceed 100 characters.", nameof(name));

        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Zone code cannot be empty.", nameof(code));

        if (code.Length > 10)
            throw new ArgumentException("Zone code cannot exceed 10 characters.", nameof(code));

        var now = DateTime.UtcNow;

        return new Zone
        {
            Id = 0,
            Name = name.Trim(),
            Code = code.Trim().ToUpperInvariant(),
            Description = description?.Trim(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a Zone from persistence.
    /// </summary>
    public static Zone Reconstitute(
        ZoneId id, string name, string code, string? description,
        bool isActive, DateTime createdAt, DateTime updatedAt)
    {
        return new Zone
        {
            Id = id,
            Name = name,
            Code = code,
            Description = description,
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
