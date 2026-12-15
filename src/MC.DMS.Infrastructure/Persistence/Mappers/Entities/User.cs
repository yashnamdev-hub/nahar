namespace MC.DMS.Infrastructure.Persistence.Mappers.Entities;

/// <summary>
/// Placeholder DTO representing a user record from the database.
/// Will be replaced by proper domain entity from MC.DMS.Domain when task 6.4 is completed.
/// </summary>
public sealed record User
{
    public Guid Id { get; init; }
    public string Username { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? WhatsappNumber { get; init; }
    public string PasswordHash { get; init; } = string.Empty;
    public string PasswordSalt { get; init; } = string.Empty;
    public Guid RoleId { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid ZoneId { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string? AvatarUrl { get; init; }
    public string LanguagePreference { get; init; } = "en";
    public bool IsActive { get; init; } = true;
    public bool IsLocked { get; init; }
    public DateTime? LockedUntil { get; init; }
    public int FailedLoginAttempts { get; init; }
    public DateTime PasswordExpiresAt { get; init; }
    public DateTime? LastLoginAt { get; init; }
}
