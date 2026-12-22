using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

public sealed class DocumentMetadataRepository : IDocumentMetadataRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public DocumentMetadataRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<DocumentMetadataFieldRecord>> GetDefinitionAsync(int docId, int? categoryId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        
        // Use the unified procedure [dms].[sp_DocumentMetadata] with Action = 'Get'
        await using var cmd = new SqlCommand("[dms].[sp_DocumentMetadata]", (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.Add(new SqlParameter("@Action", SqlDbType.NVarChar, 20) { Value = "Get" });
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = docId > 0 ? docId : DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });

        var fields = new List<DocumentMetadataFieldRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            // If procedure returned error StatusCode
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (reader.GetName(i).Equals("StatusCode", StringComparison.OrdinalIgnoreCase))
                {
                    var statusCode = Convert.ToInt32(reader.GetValue(i));
                    if (statusCode >= 400)
                    {
                        return fields;
                    }
                }
            }

            var placeholderOrdinal = reader.GetOrdinal("sPlaceholder");
            var regexOrdinal = reader.GetOrdinal("sValidationRegex");
            var maxLenOrdinal = reader.GetOrdinal("iMaxLength");
            var valOrdinal = reader.GetOrdinal("sFieldValue");

            fields.Add(new DocumentMetadataFieldRecord
            {
                MetadataFieldId = reader.GetInt32(reader.GetOrdinal("iMetadataFieldId")),
                FieldName = reader.GetString(reader.GetOrdinal("sFieldName")),
                FieldLabel = NormalizeWardDisplay(reader.GetString(reader.GetOrdinal("sFieldLabel"))) ?? string.Empty,
                DataType = reader.GetString(reader.GetOrdinal("sDataType")),
                Placeholder = reader.IsDBNull(placeholderOrdinal) ? null : NormalizeWardDisplay(reader.GetString(placeholderOrdinal)),
                ValidationRegex = reader.IsDBNull(regexOrdinal) ? null : reader.GetString(regexOrdinal),
                MaxLength = reader.IsDBNull(maxLenOrdinal) ? null : reader.GetInt32(maxLenOrdinal),
                IsRequired = reader.GetBoolean(reader.GetOrdinal("bIsRequired")),
                DisplayOrder = reader.GetInt32(reader.GetOrdinal("iDisplayOrder")),
                CurrentValue = reader.IsDBNull(valOrdinal) ? null : reader.GetString(valOrdinal)
            });
        }

        return fields;
    }

    public async Task<bool> SaveValuesAsync(int docId, int userId, IEnumerable<DocumentMetadataValueDto> values, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        
        // Use the unified procedure [dms].[sp_DocumentMetadata] with Action = 'Save'
        await using var cmd = new SqlCommand("[dms].[sp_DocumentMetadata]", (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        // Serialize values with PascalCase properties matching the SP JSON schema
        var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = null };
        var jsonValues = JsonSerializer.Serialize(values, jsonOptions);

        cmd.Parameters.Add(new SqlParameter("@Action", SqlDbType.NVarChar, 20) { Value = "Save" });
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = docId });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = userId });
        cmd.Parameters.Add(new SqlParameter("@jsonValues", SqlDbType.NVarChar, -1) { Value = jsonValues });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (reader.GetName(i).Equals("StatusCode", StringComparison.OrdinalIgnoreCase))
                {
                    var statusCode = Convert.ToInt32(reader.GetValue(i));
                    if (statusCode >= 400)
                    {
                        var msgOrdinal = reader.GetOrdinal("Message");
                        var msg = !reader.IsDBNull(msgOrdinal) ? reader.GetString(msgOrdinal) : "Metadata save failed.";
                        throw new InvalidOperationException(msg);
                    }
                }
            }
        }

        return true;
    }

    public async Task<DocumentClassificationRecord?> GetClassificationAsync(int docId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_Document_SaveClassificationAndMetadata]", (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 20) { Value = "Get" });
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = docId });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            var subCatIdOrd = reader.GetOrdinal("SubCategoryId");
            var subCatNameOrd = reader.GetOrdinal("SubCategoryName");
            var sectorOrd = reader.GetOrdinal("SectorNo");
            var fileTypeOrd = reader.GetOrdinal("DocumentFileType");

            return new DocumentClassificationRecord(
                DocId: reader.GetInt32(reader.GetOrdinal("DocId")),
                SubCategoryId: reader.IsDBNull(subCatIdOrd) ? null : reader.GetInt32(subCatIdOrd),
                SubCategoryName: reader.IsDBNull(subCatNameOrd) ? null : reader.GetString(subCatNameOrd),
                SectorNo: reader.IsDBNull(sectorOrd) ? null : reader.GetString(sectorOrd),
                DocumentFileType: reader.IsDBNull(fileTypeOrd) ? null : reader.GetString(fileTypeOrd)
            );
        }

        return null;
    }

    public async Task<bool> SaveClassificationAsync(
        int docId,
        int? subCategoryId,
        string? sectorNo,
        string? documentFileType,
        int userId,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_Document_SaveClassificationAndMetadata]", (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 20) { Value = "Save" });
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = docId });
        cmd.Parameters.Add(new SqlParameter("@iSubCategoryId", SqlDbType.Int) { Value = subCategoryId is > 0 ? subCategoryId.Value : DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sSectorNo", SqlDbType.NVarChar, 20) { Value = string.IsNullOrWhiteSpace(sectorNo) ? DBNull.Value : sectorNo.Trim() });
        cmd.Parameters.Add(new SqlParameter("@sDocumentFileType", SqlDbType.NVarChar, 100) { Value = string.IsNullOrWhiteSpace(documentFileType) ? DBNull.Value : documentFileType.Trim() });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = userId > 0 ? userId : DBNull.Value });

        var rowsAffected = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return rowsAffected > 0;
    }

    public async Task<bool> SubmitToQcAsync(int docId, int userId, string? remarks = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        
        // Use the unified procedure [dms].[sp_DocumentMetadata] with Action = 'MakerSubmitToQc'
        await using var cmd = new SqlCommand("[dms].[sp_DocumentMetadata]", (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.Add(new SqlParameter("@Action", SqlDbType.NVarChar, 20) { Value = "MakerSubmitToQc" });
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = docId });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = userId });
        cmd.Parameters.Add(new SqlParameter("@sRemarks", SqlDbType.NVarChar, -1) { Value = (object?)remarks ?? DBNull.Value });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (reader.GetName(i).Equals("StatusCode", StringComparison.OrdinalIgnoreCase))
                {
                    var statusCode = Convert.ToInt32(reader.GetValue(i));
                    if (statusCode >= 400)
                    {
                        var msgOrdinal = reader.GetOrdinal("Message");
                        var msg = !reader.IsDBNull(msgOrdinal) ? reader.GetString(msgOrdinal) : "Submit to QC failed.";
                        throw new InvalidOperationException(msg);
                    }
                }
            }
        }

        return true;
    }

    private static string? NormalizeWardDisplay(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        return Regex.Replace(
            value,
            @"\bward\b",
            match => char.IsUpper(match.Value[0]) ? "Block" : "block",
            RegexOptions.IgnoreCase);
    }
}
