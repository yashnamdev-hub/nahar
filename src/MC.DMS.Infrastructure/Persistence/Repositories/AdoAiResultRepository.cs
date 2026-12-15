using System.Data;
using System.Text.Json;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// ADO.NET repository for persisting Step 4 (LLM Classification) and Step 5 (LLM Summarization) results using stored procedures.
/// </summary>
public sealed class AdoAiResultRepository : IAiResultRepository
{
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ILogger<AdoAiResultRepository> _logger;

    public AdoAiResultRepository(
        IDbConnectionFactory connectionFactory,
        ILogger<AdoAiResultRepository> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    public async Task SaveClassificationAsync(
        int documentId,
        ClassificationResult result,
        CancellationToken ct = default)
    {
        await using var connection = (SqlConnection)await _connectionFactory.CreateConnectionAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        try
        {
            // 1. Overwrite classification and merge tags in 1 stored procedure call using DBA SP
            var tagsCsv = result.Keywords.Count > 0 ? string.Join(",", result.Keywords) : null;

            await using (var cmd = new SqlCommand("[dms].[sp_DocumentSaveAIOCRResult]", connection, transaction))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add(new SqlParameter("@iDocumentId", SqlDbType.Int) { Value = documentId });
                cmd.Parameters.Add(new SqlParameter("@sAIClassification", SqlDbType.NVarChar, 200) { Value = result.Category });
                cmd.Parameters.Add(new SqlParameter("@dAIConfidence", SqlDbType.Decimal) { Value = result.Confidence });
                cmd.Parameters.Add(new SqlParameter("@sTags", SqlDbType.NVarChar, -1) { Value = (object?)tagsCsv ?? DBNull.Value });

                await cmd.ExecuteNonQueryAsync(ct);
            }

            // 3. Audit log
            var auditDetails = JsonSerializer.Serialize(new
            {
                step = "Step 4 - LLM Classification",
                classification = result.Category,
                confidence = result.Confidence,
                tagsAdded = result.Keywords.Count
            });

            await using (var cmd = new SqlCommand("[Adt].[sp_AuditLogInsert]", connection, transaction))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.NVarChar, 50) { Value = "llm_classification_applied" });
                cmd.Parameters.Add(new SqlParameter("@sEntityType", SqlDbType.NVarChar, 50) { Value = "Document" });
                cmd.Parameters.Add(new SqlParameter("@iEntityId", SqlDbType.Int) { Value = documentId });
                cmd.Parameters.Add(new SqlParameter("@jsDetails", SqlDbType.NVarChar, -1) { Value = auditDetails });
                cmd.Parameters.Add(new SqlParameter("@sIpAddress", SqlDbType.NVarChar, 45) { Value = "0.0.0.0" });
                cmd.Parameters.Add(new SqlParameter("@sUserAgent", SqlDbType.NVarChar, 500) { Value = DBNull.Value });
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
            _logger.LogInformation("Step 4 LLM Classification persisted for document {DocumentId}.", documentId);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    public async Task SaveSummaryAsync(
        int documentId,
        SummaryResult result,
        CancellationToken ct = default)
    {
        await using var connection = (SqlConnection)await _connectionFactory.CreateConnectionAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        try
        {
            // 1. Insert into summaries table
            await using (var cmd = new SqlCommand("sp_airesult_insert_summary", connection, transaction))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add(new SqlParameter("@documentId", SqlDbType.Int) { Value = documentId });
                cmd.Parameters.Add(new SqlParameter("@summaryText", SqlDbType.NVarChar, -1) { Value = result.Summary });
                cmd.Parameters.Add(new SqlParameter("@language", SqlDbType.NVarChar, 50) { Value = result.Language });
                
                var keyPointsJson = JsonSerializer.Serialize(result.KeyPoints);
                cmd.Parameters.Add(new SqlParameter("@keyPoints", SqlDbType.NVarChar, -1) { Value = keyPointsJson });

                await cmd.ExecuteNonQueryAsync(ct);
            }

            // 2. Audit log
            var auditDetails = JsonSerializer.Serialize(new
            {
                step = "Step 5 - LLM Summarization",
                language = result.Language,
                keyPointsCount = result.KeyPoints.Count
            });

            await using (var cmd = new SqlCommand("[Adt].[sp_AuditLogInsert]", connection, transaction))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.NVarChar, 50) { Value = "llm_summary_generated" });
                cmd.Parameters.Add(new SqlParameter("@sEntityType", SqlDbType.NVarChar, 50) { Value = "Document" });
                cmd.Parameters.Add(new SqlParameter("@iEntityId", SqlDbType.Int) { Value = documentId });
                cmd.Parameters.Add(new SqlParameter("@jsDetails", SqlDbType.NVarChar, -1) { Value = auditDetails });
                cmd.Parameters.Add(new SqlParameter("@sIpAddress", SqlDbType.NVarChar, 45) { Value = "0.0.0.0" });
                cmd.Parameters.Add(new SqlParameter("@sUserAgent", SqlDbType.NVarChar, 500) { Value = DBNull.Value });
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
            _logger.LogInformation("Step 5 LLM Summary persisted for document {DocumentId}.", documentId);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<SummaryResult?> GetSummaryAsync(
        int documentId,
        CancellationToken ct = default)
    {
        await using var connection = (SqlConnection)await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_airesult_get_summary", connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@documentId", SqlDbType.Int) { Value = documentId });

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        if (!await reader.ReadAsync(ct))
            return null;

        var summary = reader.GetString(reader.GetOrdinal("ssummary_text"));
        var language = reader.GetString(reader.GetOrdinal("slanguage"));
        var keyPointsJson = reader.GetString(reader.GetOrdinal("jskey_points"));

        var keyPoints = JsonSerializer.Deserialize<string[]>(keyPointsJson) ?? Array.Empty<string>();

        return new SummaryResult(summary, language, keyPoints);
    }
}
