using System.Data;
using System.Text.Json;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// ADO.NET repository for persisting and retrieving Step 3 OCR processing results.
/// Uses stored procedures to eliminate inline queries.
/// </summary>
public sealed class AdoOcrRepository : IOcrResultRepository
{
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ILogger<AdoOcrRepository> _logger;

    public AdoOcrRepository(
        IDbConnectionFactory connectionFactory,
        ILogger<AdoOcrRepository> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    public async Task SaveOcrResultAsync(
        int documentId,
        OcrProcessingResult result,
        CancellationToken ct = default)
    {
        await using var connection = (SqlConnection)await _connectionFactory.CreateConnectionAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        try
        {
            // 1. Update the documents table with OCR results using DBA SP
            await using (var cmd = new SqlCommand("[dms].[sp_DocumentSaveAIOCRResult]", connection, transaction))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add(new SqlParameter("@iDocumentId", SqlDbType.Int) { Value = documentId });
                cmd.Parameters.Add(new SqlParameter("@sExtractedText", SqlDbType.NVarChar, -1) { Value = (object?)result.ExtractedText ?? DBNull.Value });
                // Truncate language to 100 chars to match sOCRLanguage column definition
                var ocrLang = result.DetectedLanguage?.Length > 100 ? result.DetectedLanguage[..100] : result.DetectedLanguage;
                cmd.Parameters.Add(new SqlParameter("@sOCRLanguage", SqlDbType.NVarChar, 100) { Value = (object?)ocrLang ?? DBNull.Value });
                var ocrConf = result.OverallConfidence > 999.99 ? 999.99 : result.OverallConfidence;
                cmd.Parameters.Add(new SqlParameter("@dOCRConfidence", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = (object?)(decimal?)ocrConf ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@sAIClassification", SqlDbType.NVarChar, 200) { Value = (object?)result.DocumentClassification.Category ?? DBNull.Value });
                var aiConf = (double?)result.DocumentClassification.Confidence;
                var aiConfClamped = aiConf.HasValue ? (aiConf.Value > 999.99 ? 999.99 : aiConf.Value) : (double?)null;
                cmd.Parameters.Add(new SqlParameter("@dAIConfidence", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = (object?)(decimal?)aiConfClamped ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@sTags", SqlDbType.NVarChar, -1) { Value = DBNull.Value });

                await cmd.ExecuteNonQueryAsync(ct);
            }

            // 2. Log the OCR processing event to audit_logs
            var auditDetails = JsonSerializer.Serialize(new
            {
                step = "Step 3 - Multilingual OCR",
                engineUsed = result.EngineUsed,
                detectedLanguage = result.DetectedLanguage,
                confidence = result.OverallConfidence,
                isHandwritten = result.IsHandwritten,
                classificationType = result.DocumentClassification.Category,
                classificationConfidence = (double)result.DocumentClassification.Confidence,
                regionsDetected = result.Metrics.TotalRegionsDetected,
                handwrittenRegions = result.Metrics.HandwrittenRegionCount,
                printedRegions = result.Metrics.PrintedRegionCount,
                durationMs = result.Metrics.TotalDuration.TotalMilliseconds
            });

            await using (var cmd = new SqlCommand("[Adt].[sp_AuditLogInsert]", connection, transaction))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.NVarChar, 50) { Value = "ocr_step3_processed" });
                cmd.Parameters.Add(new SqlParameter("@sEntityType", SqlDbType.NVarChar, 50) { Value = "Document" });
                cmd.Parameters.Add(new SqlParameter("@iEntityId", SqlDbType.Int) { Value = documentId });
                cmd.Parameters.Add(new SqlParameter("@jsDetails", SqlDbType.NVarChar, -1) { Value = auditDetails });
                cmd.Parameters.Add(new SqlParameter("@sIpAddress", SqlDbType.NVarChar, 45) { Value = "0.0.0.0" });
                cmd.Parameters.Add(new SqlParameter("@sUserAgent", SqlDbType.NVarChar, 500) { Value = DBNull.Value });

                await cmd.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);

            _logger.LogInformation(
                "Step 3 OCR result persisted for document {DocumentId} — " +
                "Language: {Language}, Confidence: {Confidence:P1}, Classification: {Classification}",
                documentId, result.DetectedLanguage, result.OverallConfidence,
                result.DocumentClassification.Category);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<OcrStoredResult?> GetOcrResultAsync(
        int documentId,
        CancellationToken ct = default)
    {
        await using var connection = (SqlConnection)await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_ocr_get_result", connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@documentId", SqlDbType.Int) { Value = documentId });

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        if (!await reader.ReadAsync(ct))
            return null;

        return new OcrStoredResult(
            DocumentId: reader.GetInt32(reader.GetOrdinal("uid")),
            ExtractedText: reader.IsDBNull(reader.GetOrdinal("textracted_text"))
                ? null : reader.GetString(reader.GetOrdinal("textracted_text")),
            OcrLanguage: reader.IsDBNull(reader.GetOrdinal("socr_language"))
                ? null : reader.GetString(reader.GetOrdinal("socr_language")),
            OcrConfidence: reader.IsDBNull(reader.GetOrdinal("dcocr_confidence"))
                ? null : (double)reader.GetDecimal(reader.GetOrdinal("dcocr_confidence")),
            AiClassification: reader.IsDBNull(reader.GetOrdinal("sai_classification"))
                ? null : reader.GetString(reader.GetOrdinal("sai_classification")),
            AiConfidence: reader.IsDBNull(reader.GetOrdinal("dcai_confidence"))
                ? null : (double)reader.GetDecimal(reader.GetOrdinal("dcai_confidence")));
    }
}
