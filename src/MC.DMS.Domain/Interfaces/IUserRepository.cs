using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for user CRUD and security operations.
/// </summary>
public interface IUserRepository
{
    Task<UserRecord?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<UserRecord?> GetByUsernameAsync(string username, CancellationToken ct = default);

    Task<UserRecord?> GetByUsernameOrEmailAsync(string identifier, CancellationToken ct = default);

    Task<PagedResult<UserRecord>> GetPagedAsync(
        PaginationParams pagination,
        UserFilterParams? filter = null,
        CancellationToken ct = default);

    Task<int> CreateAsync(CreateUserParams user, CancellationToken ct = default);

    Task<bool> UpdateAsync(int id, UpdateUserParams user, CancellationToken ct = default);

    Task<bool> DeactivateAsync(int id, CancellationToken ct = default);

    Task<bool> UpdateFailedLoginAttemptsAsync(int id, int attempts, CancellationToken ct = default);

    Task<bool> LockAccountAsync(int id, DateTime lockedUntil, CancellationToken ct = default);

    Task<bool> UnlockAccountAsync(int id, CancellationToken ct = default);

    Task<bool> UpdatePasswordAsync(int id, string passwordHash, string passwordSalt, DateTime passwordExpiresAt, CancellationToken ct = default);

    /// <summary>
    /// Retrieves all users for report generation, scoped by zone/department.
    /// Returns lightweight records with department/zone names for reporting.
    /// </summary>
    Task<IReadOnlyList<UserReportEntry>> GetAllForReportAsync(
        int? zoneId = null,
        int? departmentId = null,
        CancellationToken ct = default);
}

/// <summary>
/// Filter parameters for user queries.
/// </summary>
public sealed record UserFilterParams
{
    public int? ZoneId { get; init; }
    public int? DepartmentId { get; init; }
    public int? RoleId { get; init; }
    public bool? IsActive { get; init; }
    public string? SearchText { get; init; }
}

/// <summary>
/// Lightweight user record returned from the repository layer.
/// </summary>
public sealed record UserRecord
{
    public int Id { get; init; }
    public string Username { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? WhatsappNumber { get; init; }
    public string PasswordHash { get; init; } = string.Empty;
    public string PasswordSalt { get; init; } = string.Empty;
    public int RoleId { get; init; }
    public string? RoleName { get; init; }
    public string? Role { get; init; }
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public int? ZoneId { get; init; }
    public string? ZoneName { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string? AvatarUrl { get; init; }
    public string LanguagePreference { get; init; } = "en";
    public bool IsActive { get; init; }
    public bool IsLocked { get; init; }
    public DateTime? LockedUntil { get; init; }
    public int FailedLoginAttempts { get; init; }
    public DateTime? PasswordExpiresAt { get; init; }
    public DateTime? LastLoginAt { get; init; }
}

/// <summary>
/// Parameters for creating a new user.
/// </summary>
public sealed record CreateUserParams
{
    public required string Username { get; init; }
    public required string Email { get; init; }
    public string? Phone { get; init; }
    public string? WhatsappNumber { get; init; }
    public required string PasswordHash { get; init; }
    public required string PasswordSalt { get; init; }
    public required int RoleId { get; init; }
    public int? DepartmentId { get; init; }
    public int? ZoneId { get; init; }
    public required string FullName { get; init; }
    public string? AvatarUrl { get; init; }
    public string LanguagePreference { get; init; } = "en";
    public required DateTime PasswordExpiresAt { get; init; }
}

/// <summary>
/// Parameters for updating an existing user's profile.
/// </summary>
public sealed record UpdateUserParams
{
    public required string Email { get; init; }
    public string? Phone { get; init; }
    public string? WhatsappNumber { get; init; }
    public required int RoleId { get; init; }
    public required int DepartmentId { get; init; }
    public required int ZoneId { get; init; }
    public required string FullName { get; init; }
    public string? AvatarUrl { get; init; }
    public required string LanguagePreference { get; init; }
}

/// <summary>
/// Lightweight user entry for report generation including department/zone names.
/// </summary>
public sealed record UserReportEntry
{
    public int Id { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string? DepartmentName { get; init; }
    public string? ZoneName { get; init; }
}
