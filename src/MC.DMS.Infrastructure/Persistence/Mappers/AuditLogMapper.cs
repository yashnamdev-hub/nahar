using System.Data.Common;
using MC.DMS.Infrastructure.Persistence.Mappers.Entities;

namespace MC.DMS.Infrastructure.Persistence.Mappers;

/// <summary>
/// Maps DbDataReader rows to AuditLog entity.
/// Uses ordinal-based access with IsDBNull checks for nullable columns.
/// Column names use MSSQL Hungarian notation.
/// </summary>
public static class AuditLogMapper
{
    /// <summary>
    /// Maps the current row of a DbDataReader to an AuditLog record.
    /// Expects all Audit.audit_logs table columns in the result set.
    /// </summary>
    public static AuditLog Map(DbDataReader reader)
    {
        return new AuditLog
        {
            Id = reader.GetGuid(reader.GetOrdinal("uid")),
            UserId = GetNullableGuid(reader, "uuser_id"),
            Action = reader.GetString(reader.GetOrdinal("saction")),
            EntityType = reader.GetString(reader.GetOrdinal("sentity_type")),
            EntityId = GetNullableGuid(reader, "uentity_id"),
            Details = reader.GetString(reader.GetOrdinal("jsdetails")),
            IpAddress = GetNullableString(reader, "sip_address"),
            UserAgent = GetNullableString(reader, "suser_agent"),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at"))
        };
    }

    private static string? GetNullableString(DbDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static Guid? GetNullableGuid(DbDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetGuid(ordinal);
    }
}
