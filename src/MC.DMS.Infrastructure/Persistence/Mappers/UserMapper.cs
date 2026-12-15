using System.Data.Common;
using MC.DMS.Infrastructure.Persistence.Mappers.Entities;

namespace MC.DMS.Infrastructure.Persistence.Mappers;

/// <summary>
/// Maps DbDataReader rows to User entity.
/// Uses ordinal-based access with IsDBNull checks for nullable columns.
/// Column names use MSSQL Hungarian notation.
/// </summary>
public static class UserMapper
{
    /// <summary>
    /// Maps the current row of a DbDataReader to a User record.
    /// Expects all Core.users table columns in the result set.
    /// </summary>
    public static User Map(DbDataReader reader)
    {
        return new User
        {
            Id = reader.GetGuid(reader.GetOrdinal("uid")),
            Username = reader.GetString(reader.GetOrdinal("susername")),
            Email = reader.GetString(reader.GetOrdinal("semail")),
            Phone = GetNullableString(reader, "sphone"),
            WhatsappNumber = GetNullableString(reader, "swhatsapp_number"),
            PasswordHash = reader.GetString(reader.GetOrdinal("spassword_hash")),
            PasswordSalt = reader.GetString(reader.GetOrdinal("spassword_salt")),
            RoleId = reader.GetGuid(reader.GetOrdinal("urole_id")),
            DepartmentId = reader.GetGuid(reader.GetOrdinal("udepartment_id")),
            ZoneId = reader.GetGuid(reader.GetOrdinal("uzone_id")),
            FullName = reader.GetString(reader.GetOrdinal("sfull_name")),
            AvatarUrl = GetNullableString(reader, "savatar_url"),
            LanguagePreference = reader.GetString(reader.GetOrdinal("slanguage_preference")),
            IsActive = reader.GetBoolean(reader.GetOrdinal("bis_active")),
            IsLocked = reader.GetBoolean(reader.GetOrdinal("bis_locked")),
            LockedUntil = GetNullableDateTime(reader, "dtlocked_until"),
            FailedLoginAttempts = reader.GetInt32(reader.GetOrdinal("ifailed_login_attempts")),
            PasswordExpiresAt = reader.GetDateTime(reader.GetOrdinal("dtpassword_expires_at")),
            LastLoginAt = GetNullableDateTime(reader, "dtlast_login_at")
        };
    }

    private static string? GetNullableString(DbDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static DateTime? GetNullableDateTime(DbDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);
    }
}
