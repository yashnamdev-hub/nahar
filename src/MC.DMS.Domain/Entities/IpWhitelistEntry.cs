using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents an IP address entry in the system whitelist.
/// </summary>
public class IpWhitelistEntry
{
    public int Id { get; private set; }
    public string IpAddress { get; private set; } = default!;
    public string? Description { get; private set; }
    public UserId AddedBy { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private IpWhitelistEntry() { }

    /// <summary>
    /// Creates a new IpWhitelistEntry with domain validation.
    /// </summary>
    public static IpWhitelistEntry Create(string ipAddress, UserId addedBy, string? description = null)
    {
        if (string.IsNullOrWhiteSpace(ipAddress))
            throw new ArgumentException("IP address cannot be empty.", nameof(ipAddress));

        if (!IsValidIpAddress(ipAddress.Trim()))
            throw new ArgumentException($"'{ipAddress}' is not a valid IPv4 or IPv6 address.", nameof(ipAddress));

        return new IpWhitelistEntry
        {
            Id = 0,
            IpAddress = ipAddress.Trim(),
            Description = description?.Trim(),
            AddedBy = addedBy,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Reconstitutes an IpWhitelistEntry from persistence.
    /// </summary>
    public static IpWhitelistEntry Reconstitute(
        int id, string ipAddress, string? description,
        UserId addedBy, bool isActive, DateTime createdAt)
    {
        return new IpWhitelistEntry
        {
            Id = id,
            IpAddress = ipAddress,
            Description = description,
            AddedBy = addedBy,
            IsActive = isActive,
            CreatedAt = createdAt
        };
    }

    public void Deactivate()
    {
        IsActive = false;
    }

    public void Activate()
    {
        IsActive = true;
    }

    private static bool IsValidIpAddress(string ip)
    {
        return System.Net.IPAddress.TryParse(ip, out _);
    }
}
