using MC.DMS.Domain.Enums;
using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a retention policy configuration for a document category.
/// </summary>
public class RetentionPolicy
{
    public int Id { get; private set; }
    public CategoryId CategoryId { get; private set; }
    public int RetentionDays { get; private set; }
    public RetentionAction Action { get; private set; }
    public bool IsActive { get; private set; }
    public UserId CreatedBy { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private RetentionPolicy() { }

    /// <summary>
    /// Creates a new RetentionPolicy with domain validation.
    /// </summary>
    public static RetentionPolicy Create(
        CategoryId categoryId,
        int retentionDays,
        RetentionAction action,
        UserId createdBy)
    {
        if (retentionDays <= 0)
            throw new ArgumentException("Retention days must be a positive number.", nameof(retentionDays));

        var now = DateTime.UtcNow;

        return new RetentionPolicy
        {
            Id = 0,
            CategoryId = categoryId,
            RetentionDays = retentionDays,
            Action = action,
            IsActive = true,
            CreatedBy = createdBy,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a RetentionPolicy from persistence.
    /// </summary>
    public static RetentionPolicy Reconstitute(
        int id, CategoryId categoryId, int retentionDays,
        RetentionAction action, bool isActive, UserId createdBy,
        DateTime createdAt, DateTime updatedAt)
    {
        return new RetentionPolicy
        {
            Id = id,
            CategoryId = categoryId,
            RetentionDays = retentionDays,
            Action = action,
            IsActive = isActive,
            CreatedBy = createdBy,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }

    /// <summary>
    /// Updates the retention policy configuration.
    /// </summary>
    public void Update(int retentionDays, RetentionAction action)
    {
        if (retentionDays <= 0)
            throw new ArgumentException("Retention days must be a positive number.", nameof(retentionDays));

        RetentionDays = retentionDays;
        Action = action;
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
}
