using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a document category (e.g., Birth Certificate, Land Records).
/// </summary>
public class Category
{
    public CategoryId Id { get; private set; }
    public string Name { get; private set; } = default!;
    public string? NamePa { get; private set; }
    public string? Description { get; private set; }
    public string? ColorCode { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private Category() { }

    /// <summary>
    /// Creates a new Category with domain validation.
    /// </summary>
    public static Category Create(
        string name,
        string? namePa = null,
        string? description = null,
        string? colorCode = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Category name cannot be empty.", nameof(name));

        if (name.Length > 100)
            throw new ArgumentException("Category name cannot exceed 100 characters.", nameof(name));

        if (colorCode is not null && !IsValidHexColor(colorCode))
            throw new ArgumentException("Color code must be a valid hex color (e.g., #FF5733).", nameof(colorCode));

        var now = DateTime.UtcNow;

        return new Category
        {
            Id = 0,
            Name = name.Trim(),
            NamePa = namePa?.Trim(),
            Description = description?.Trim(),
            ColorCode = colorCode?.Trim().ToUpperInvariant(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a Category from persistence.
    /// </summary>
    public static Category Reconstitute(
        CategoryId id, string name, string? namePa, string? description,
        string? colorCode, bool isActive, DateTime createdAt, DateTime updatedAt)
    {
        return new Category
        {
            Id = id,
            Name = name,
            NamePa = namePa,
            Description = description,
            ColorCode = colorCode,
            IsActive = isActive,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }

    public void Update(string name, string? namePa, string? description, string? colorCode)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Category name cannot be empty.", nameof(name));

        Name = name.Trim();
        NamePa = namePa?.Trim();
        Description = description?.Trim();
        ColorCode = colorCode?.Trim().ToUpperInvariant();
        UpdatedAt = DateTime.UtcNow;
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

    private static bool IsValidHexColor(string color)
    {
        if (string.IsNullOrWhiteSpace(color)) return false;
        var trimmed = color.Trim();
        if (!trimmed.StartsWith('#')) return false;
        return trimmed.Length == 7 && trimmed[1..].All(c => "0123456789ABCDEFabcdef".Contains(c));
    }
}
