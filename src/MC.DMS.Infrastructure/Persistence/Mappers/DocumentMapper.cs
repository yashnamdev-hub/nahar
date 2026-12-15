using System.Data.Common;
using MC.DMS.Infrastructure.Persistence.Mappers.Entities;

namespace MC.DMS.Infrastructure.Persistence.Mappers;

/// <summary>
/// Maps DbDataReader rows to Document entity and DocumentSummary DTO.
/// Uses ordinal-based access with IsDBNull checks for nullable columns.
/// Column names use MSSQL Hungarian notation.
/// </summary>
public static class DocumentMapper
{
    /// <summary>
    /// Maps the current row of a DbDataReader to a Document record.
    /// Expects all [dms].[Documents] table columns in the result set.
    /// </summary>
    public static Document Map(DbDataReader reader)
    {
        return new Document
        {
            Id = reader.GetGuid(reader.GetOrdinal("uid")),
            Title = reader.GetString(reader.GetOrdinal("stitle")),
            TitlePa = GetNullableString(reader, "stitle_pa"),
            Filename = reader.GetString(reader.GetOrdinal("sfile_name")),
            FileExtension = reader.GetString(reader.GetOrdinal("sfile_extension")),
            FileSizeBytes = reader.GetInt64(reader.GetOrdinal("lfile_size_bytes")),
            MimeType = reader.GetString(reader.GetOrdinal("smime_type")),
            StorageKey = reader.GetString(reader.GetOrdinal("sstorage_key")),
            EncryptionKeyId = reader.GetString(reader.GetOrdinal("sencryption_key_id")),
            CategoryId = GetNullableGuid(reader, "ucategory_id"),
            DepartmentId = reader.GetGuid(reader.GetOrdinal("udepartment_id")),
            ZoneId = reader.GetGuid(reader.GetOrdinal("uzone_id")),
            WardId = GetNullableGuid(reader, "uward_id"),
            UploadedBy = reader.GetGuid(reader.GetOrdinal("uuploaded_by")),
            Description = GetNullableString(reader, "tdescription"),
            ExtractedText = GetNullableString(reader, "textracted_text"),
            OcrLanguage = GetNullableString(reader, "socr_language"),
            OcrConfidence = GetNullableDecimal(reader, "dcocr_confidence"),
            AiClassification = GetNullableString(reader, "sai_classification"),
            AiConfidence = GetNullableDecimal(reader, "dcai_confidence"),
            Status = reader.GetString(reader.GetOrdinal("sstatus")),
            IsDeleted = reader.GetBoolean(reader.GetOrdinal("bIsDeleted")),
            DeletedAt = GetNullableDateTime(reader, "dtdeleted_at"),
            DeletedBy = GetNullableGuid(reader, "udeleted_by"),
            RetentionExpiresAt = GetNullableDateTime(reader, "dtretention_expires_at"),
            Version = reader.GetInt32(reader.GetOrdinal("iversion")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
        };
    }

    /// <summary>
    /// Maps the current row of a DbDataReader to a DocumentSummary DTO.
    /// Expects a joined query with category_name and uploader_name aliases.
    /// </summary>
    public static DocumentSummary MapToSummary(DbDataReader reader)
    {
        return new DocumentSummary
        {
            Id = reader.GetGuid(reader.GetOrdinal("uid")),
            Title = reader.GetString(reader.GetOrdinal("stitle")),
            Filename = reader.GetString(reader.GetOrdinal("sfile_name")),
            CategoryName = GetNullableString(reader, "category_name"),
            Status = reader.GetString(reader.GetOrdinal("sstatus")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UploaderName = GetNullableString(reader, "uploader_name")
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

    private static decimal? GetNullableDecimal(DbDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetDecimal(ordinal);
    }

    private static DateTime? GetNullableDateTime(DbDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);
    }
}
