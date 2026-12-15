using System.Data.Common;
using MC.DMS.Infrastructure.Persistence.Mappers.Entities;

namespace MC.DMS.Infrastructure.Persistence.Mappers;

/// <summary>
/// Maps DbDataReader rows to Category entity.
/// Uses ordinal-based access with IsDBNull checks for nullable columns.
/// Column names use MSSQL Hungarian notation.
/// </summary>
public static class CategoryMapper
{
    /// <summary>
    /// Maps the current row of a DbDataReader to a Category record.
    /// Expects all Document.categories table columns in the result set.
    /// </summary>
    public static Category Map(DbDataReader reader)
    {
        return new Category
        {
            Id = reader.GetGuid(reader.GetOrdinal("uid")),
            Name = reader.GetString(reader.GetOrdinal("sname")),
            NamePa = GetNullableString(reader, "sname_pa"),
            Description = GetNullableString(reader, "tdescription"),
            ColorCode = reader.GetString(reader.GetOrdinal("scolor_code")),
            IsActive = reader.GetBoolean(reader.GetOrdinal("bis_active")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
        };
    }

    private static string? GetNullableString(DbDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }
}
