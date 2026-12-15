using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a role with hierarchical level and JSONB permissions.
/// </summary>
public class Role
{
    public RoleId Id { get; private set; }
    public string Name { get; private set; } = default!;
    public int Level { get; private set; }
    public string PermissionsJson { get; private set; } = default!;
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private Role() { }

    /// <summary>
    /// Creates a new Role with domain validation.
    /// </summary>
    public static Role Create(string name, int level, string permissionsJson)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Role name cannot be empty.", nameof(name));

        if (name.Length > 50)
            throw new ArgumentException("Role name cannot exceed 50 characters.", nameof(name));

        if (level < 1 || level > 5)
            throw new ArgumentException("Role level must be between 1 and 5.", nameof(level));

        if (string.IsNullOrWhiteSpace(permissionsJson))
            throw new ArgumentException("Permissions JSON cannot be empty.", nameof(permissionsJson));

        var now = DateTime.UtcNow;

        return new Role
        {
            Id = 0,
            Name = name.Trim(),
            Level = level,
            PermissionsJson = permissionsJson,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a Role from persistence.
    /// </summary>
    public static Role Reconstitute(
        RoleId id, string name, int level, string permissionsJson,
        DateTime createdAt, DateTime updatedAt)
    {
        return new Role
        {
            Id = id,
            Name = name,
            Level = level,
            PermissionsJson = permissionsJson,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }

    public void UpdatePermissions(string permissionsJson)
    {
        if (string.IsNullOrWhiteSpace(permissionsJson))
            throw new ArgumentException("Permissions JSON cannot be empty.", nameof(permissionsJson));

        PermissionsJson = permissionsJson;
        UpdatedAt = DateTime.UtcNow;
    }
}
