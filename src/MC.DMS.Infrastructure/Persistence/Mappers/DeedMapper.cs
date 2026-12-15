using System.Data.Common;
using MC.DMS.Infrastructure.Persistence.Mappers.Entities;

namespace MC.DMS.Infrastructure.Persistence.Mappers;

/// <summary>
/// Maps DbDataReader rows to DeedRecord entity.
/// Uses ordinal-based access with IsDBNull checks for nullable columns.
/// Column names use MSSQL Hungarian notation.
/// </summary>
public static class DeedMapper
{
    /// <summary>
    /// Maps the current row of a DbDataReader to a DeedRecord.
    /// Expects all Workflow.deed_records table columns in the result set.
    /// </summary>
    public static DeedRecord Map(DbDataReader reader)
    {
        return new DeedRecord
        {
            Id = reader.GetGuid(reader.GetOrdinal("uid")),
            DeedNumber = reader.GetString(reader.GetOrdinal("sdeed_number")),
            GrantorName = reader.GetString(reader.GetOrdinal("sgrantor_name")),
            GranteeName = reader.GetString(reader.GetOrdinal("sgrantee_name")),
            RecordedDate = DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("dtrecorded_date"))),
            BookNumber = GetNullableString(reader, "sbook_number"),
            PageNumber = GetNullableString(reader, "spage_number"),
            PropertyDescription = GetNullableString(reader, "tproperty_description"),
            ZoneId = GetNullableGuid(reader, "uzone_id"),
            WardId = GetNullableGuid(reader, "uward_id"),
            CreatedBy = reader.GetGuid(reader.GetOrdinal("ucreated_by")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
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
