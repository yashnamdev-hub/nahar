using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a deed record in the municipal deed register.
/// </summary>
public class DeedRecord
{
    public DeedId Id { get; private set; }
    public string DeedNumber { get; private set; } = default!;
    public string GrantorName { get; private set; } = default!;
    public string GranteeName { get; private set; } = default!;
    public DateTime RecordedDate { get; private set; }
    public string? BookNumber { get; private set; }
    public string? PageNumber { get; private set; }
    public string? PropertyDescription { get; private set; }
    public ZoneId ZoneId { get; private set; }
    public WardId? WardId { get; private set; }
    public UserId CreatedBy { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private DeedRecord() { }

    /// <summary>
    /// Creates a new DeedRecord with domain validation.
    /// </summary>
    public static DeedRecord Create(
        string deedNumber,
        string grantorName,
        string granteeName,
        DateTime recordedDate,
        ZoneId zoneId,
        UserId createdBy,
        string? bookNumber = null,
        string? pageNumber = null,
        string? propertyDescription = null,
        WardId? wardId = null)
    {
        if (string.IsNullOrWhiteSpace(deedNumber))
            throw new ArgumentException("Deed number cannot be empty.", nameof(deedNumber));

        if (deedNumber.Length > 50)
            throw new ArgumentException("Deed number cannot exceed 50 characters.", nameof(deedNumber));

        if (string.IsNullOrWhiteSpace(grantorName))
            throw new ArgumentException("Grantor name cannot be empty.", nameof(grantorName));

        if (string.IsNullOrWhiteSpace(granteeName))
            throw new ArgumentException("Grantee name cannot be empty.", nameof(granteeName));

        if (recordedDate > DateTime.UtcNow)
            throw new ArgumentException("Recorded date cannot be in the future.", nameof(recordedDate));

        var now = DateTime.UtcNow;

        return new DeedRecord
        {
            Id = 0,
            DeedNumber = deedNumber.Trim(),
            GrantorName = grantorName.Trim(),
            GranteeName = granteeName.Trim(),
            RecordedDate = recordedDate,
            BookNumber = bookNumber?.Trim(),
            PageNumber = pageNumber?.Trim(),
            PropertyDescription = propertyDescription?.Trim(),
            ZoneId = zoneId,
            WardId = wardId,
            CreatedBy = createdBy,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a DeedRecord from persistence.
    /// </summary>
    public static DeedRecord Reconstitute(
        DeedId id, string deedNumber, string grantorName, string granteeName,
        DateTime recordedDate, string? bookNumber, string? pageNumber,
        string? propertyDescription, ZoneId zoneId, WardId? wardId,
        UserId createdBy, DateTime createdAt, DateTime updatedAt)
    {
        return new DeedRecord
        {
            Id = id,
            DeedNumber = deedNumber,
            GrantorName = grantorName,
            GranteeName = granteeName,
            RecordedDate = recordedDate,
            BookNumber = bookNumber,
            PageNumber = pageNumber,
            PropertyDescription = propertyDescription,
            ZoneId = zoneId,
            WardId = wardId,
            CreatedBy = createdBy,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }
}
