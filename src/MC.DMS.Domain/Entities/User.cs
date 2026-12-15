using MC.DMS.Domain.Enums;
using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a user in the MC Ludhiana DMS system.
/// Contains lockout logic, password expiration checks, and role assignment.
/// </summary>
public class User
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(30);

    public UserId Id { get; private set; }
    public string Username { get; private set; } = default!;
    public Email Email { get; private set; }
    public PhoneNumber Phone { get; private set; }
    public string? WhatsAppNumber { get; private set; }
    public PasswordHash PasswordHash { get; private set; }
    public RoleId RoleId { get; private set; }
    public DepartmentId DepartmentId { get; private set; }
    public ZoneId ZoneId { get; private set; }
    public string FullName { get; private set; } = default!;
    public string? AvatarUrl { get; private set; }
    public string LanguagePreference { get; private set; } = "en";
    public bool IsActive { get; private set; }
    public bool IsLocked { get; private set; }
    public DateTime? LockedUntil { get; private set; }
    public int FailedLoginAttempts { get; private set; }
    public DateTime? PasswordExpiresAt { get; private set; }
    public DateTime? LastLoginAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private User() { }

    /// <summary>
    /// Creates a new User with full domain validation.
    /// </summary>
    public static User Create(
        string username,
        Email email,
        PhoneNumber phone,
        PasswordHash passwordHash,
        RoleId roleId,
        DepartmentId departmentId,
        ZoneId zoneId,
        string fullName,
        string? whatsAppNumber = null,
        string languagePreference = "en",
        DateTime? passwordExpiresAt = null)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new ArgumentException("Username cannot be empty.", nameof(username));

        if (username.Length < 3 || username.Length > 50)
            throw new ArgumentException("Username must be between 3 and 50 characters.", nameof(username));

        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name cannot be empty.", nameof(fullName));

        if (fullName.Length > 100)
            throw new ArgumentException("Full name cannot exceed 100 characters.", nameof(fullName));

        var now = DateTime.UtcNow;

        return new User
        {
            Id = 0,
            Username = username.Trim().ToLowerInvariant(),
            Email = email,
            Phone = phone,
            WhatsAppNumber = whatsAppNumber,
            PasswordHash = passwordHash,
            RoleId = roleId,
            DepartmentId = departmentId,
            ZoneId = zoneId,
            FullName = fullName.Trim(),
            LanguagePreference = languagePreference,
            IsActive = true,
            IsLocked = false,
            LockedUntil = null,
            FailedLoginAttempts = 0,
            PasswordExpiresAt = passwordExpiresAt ?? now.AddDays(90),
            LastLoginAt = null,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes a User from persistence (no validation, used by mappers).
    /// </summary>
    public static User Reconstitute(
        UserId id, string username, Email email, PhoneNumber phone,
        string? whatsAppNumber, PasswordHash passwordHash, RoleId roleId,
        DepartmentId departmentId, ZoneId zoneId, string fullName,
        string? avatarUrl, string languagePreference, bool isActive,
        bool isLocked, DateTime? lockedUntil, int failedLoginAttempts,
        DateTime? passwordExpiresAt, DateTime? lastLoginAt,
        DateTime createdAt, DateTime updatedAt)
    {
        return new User
        {
            Id = id,
            Username = username,
            Email = email,
            Phone = phone,
            WhatsAppNumber = whatsAppNumber,
            PasswordHash = passwordHash,
            RoleId = roleId,
            DepartmentId = departmentId,
            ZoneId = zoneId,
            FullName = fullName,
            AvatarUrl = avatarUrl,
            LanguagePreference = languagePreference,
            IsActive = isActive,
            IsLocked = isLocked,
            LockedUntil = lockedUntil,
            FailedLoginAttempts = failedLoginAttempts,
            PasswordExpiresAt = passwordExpiresAt,
            LastLoginAt = lastLoginAt,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }

    /// <summary>
    /// Returns true if the user is currently locked out (locked flag set AND lock hasn't expired).
    /// </summary>
    public bool IsLockedOut => IsLocked && LockedUntil.HasValue && LockedUntil.Value > DateTime.UtcNow;

    /// <summary>
    /// Returns true if the user's password has expired.
    /// </summary>
    public bool IsPasswordExpired => PasswordExpiresAt.HasValue && PasswordExpiresAt.Value <= DateTime.UtcNow;

    /// <summary>
    /// Locks the user account for the configured lockout duration.
    /// </summary>
    public void LockAccount()
    {
        IsLocked = true;
        LockedUntil = DateTime.UtcNow.Add(LockoutDuration);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Unlocks the user account and resets failed login attempts.
    /// </summary>
    public void UnlockAccount()
    {
        IsLocked = false;
        LockedUntil = null;
        FailedLoginAttempts = 0;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Increments the failed login attempt counter. Auto-locks at threshold (5 attempts).
    /// </summary>
    public void IncrementFailedAttempts()
    {
        FailedLoginAttempts++;

        if (FailedLoginAttempts >= MaxFailedAttempts)
        {
            LockAccount();
        }

        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Records a successful login, resetting failed attempts and updating last login time.
    /// </summary>
    public void RecordSuccessfulLogin()
    {
        FailedLoginAttempts = 0;
        LastLoginAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Updates the user's password and resets expiration.
    /// </summary>
    public void ChangePassword(PasswordHash newPasswordHash, int expirationDays = 90)
    {
        PasswordHash = newPasswordHash;
        PasswordExpiresAt = DateTime.UtcNow.AddDays(expirationDays);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Deactivates the user account.
    /// </summary>
    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Activates the user account.
    /// </summary>
    public void Activate()
    {
        IsActive = true;
        UpdatedAt = DateTime.UtcNow;
    }
}
