using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a department within a zone.
/// </summary>
public class Department
{
    public DepartmentId Id { get; private set; }
    public ZoneId ZoneId { get; private set; }
    public string Name { get; private set; } = default!;
    public string Code { get; private set; } = default!;
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private Department() { }

    /// <summary>
    /// Creates a new Department with domain validation.
    /// </summary>
    public static Department Create(ZoneId zoneId, string name, string code)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Department name cannot be empty.", nameof(name));

        if (name.Length > 100)
            throw new ArgumentException("Department name cannot exceed 100 characters.", nameof(name));

        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Department code cannot be empty.", nameof(code));

        if (code.Length > 10)
            throw new ArgumentException("Department code cannot exceed 10 characters.", nameof(code));

        var now = DateTime.UtcNow;

        return new Department
        {
            Id = 0,
            ZoneId = zoneId,
            Name = name.Trim(),
            Code = code.Trim().ToUpperInvariant(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a Department from persistence.
    /// </summary>
    public static Department Reconstitute(
        DepartmentId id, ZoneId zoneId, string name, string code,
        bool isActive, DateTime createdAt, DateTime updatedAt)
    {
        return new Department
        {
            Id = id,
            ZoneId = zoneId,
            Name = name,
            Code = code,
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
