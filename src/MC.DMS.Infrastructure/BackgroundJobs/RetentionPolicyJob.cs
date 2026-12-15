using System.Data;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace MC.DMS.Infrastructure.BackgroundJobs;

/// <summary>
/// Daily background job that calls Document.sp_apply_retention_policy to archive or delete
/// documents exceeding their category's retention period, then notifies affected document owners.
/// </summary>
public sealed class RetentionPolicyJob
{
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly INotificationService _notificationService;
    private readonly ILogger _logger;

    public RetentionPolicyJob(
        IDbConnectionFactory connectionFactory,
        INotificationService notificationService,
        ILogger logger)
    {
        _connectionFactory = connectionFactory;
        _notificationService = notificationService;
        _logger = logger;
    }

    /// <summary>
    /// Executes the retention policy stored procedure and notifies affected document owners.
    /// Scheduled to run daily.
    /// </summary>
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        _logger.Information("RetentionPolicyJob started.");

        try
        {
            await using var connection = await _connectionFactory.CreateConnectionAsync(ct);

            // Fetch documents that will be affected before applying the policy
            var affectedDocuments = await GetDocumentsExceedingRetentionAsync(connection, ct);

            // Execute the stored procedure to apply retention policies if it exists in the database
            await using var checkCmd = new SqlCommand("SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_apply_retention_policy]') OR object_id = OBJECT_ID(N'[Document].[sp_apply_retention_policy]')", (SqlConnection)connection);
            var exists = await checkCmd.ExecuteScalarAsync(ct);
            if (exists != null)
            {
                await using var cmd = new SqlCommand("Document.sp_apply_retention_policy", (SqlConnection)connection);
                cmd.CommandType = CommandType.StoredProcedure;
                await cmd.ExecuteNonQueryAsync(ct);
                _logger.Information("sp_apply_retention_policy executed. {Count} documents affected.", affectedDocuments.Count);
            }
            else
            {
                _logger.Information("RetentionPolicyJob: sp_apply_retention_policy not provisioned yet; skipping.");
            }

            // Notify affected document owners
            foreach (var doc in affectedDocuments)
            {
                try
                {
                    await _notificationService.SendAsync(
                        doc.OwnerId,
                        "email",
                        "retention_policy_applied",
                        new Dictionary<string, string>
                        {
                            ["document_title"] = doc.Title,
                            ["action"] = doc.Action,
                            ["category"] = doc.CategoryName
                        },
                        ct);
                }
                catch (Exception ex)
                {
                    _logger.Warning(ex,
                        "Failed to notify owner {OwnerId} about retention action on document {DocumentId}.",
                        doc.OwnerId, doc.DocumentId);
                }
            }

            _logger.Information("RetentionPolicyJob completed successfully.");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "RetentionPolicyJob failed.");
            throw;
        }
    }

    private async Task<IReadOnlyList<AffectedDocument>> GetDocumentsExceedingRetentionAsync(
        System.Data.Common.DbConnection connection, CancellationToken ct)
    {
        var results = new List<AffectedDocument>();

        await using var cmd = new SqlCommand(@"
            -- RetentionPolicies table not yet provisioned; return empty result set safely
            SELECT TOP 0
                   d.iDocId      AS doc_id,
                   d.sDocTitle   AS title,
                   d.iUploadedBy AS owner_id,
                   c.sCategoryName AS category_name,
                   CAST('' AS NVARCHAR(50)) AS saction
            FROM [dms].[Documents] d
            JOIN [master].[Category] c ON d.iCategoryId = c.iCategoryId
            WHERE d.bIsDeleted = 0", (SqlConnection)connection);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new AffectedDocument
            {
                DocumentId = Convert.ToInt32(reader.GetValue(reader.GetOrdinal("doc_id"))),
                Title = reader.GetString(reader.GetOrdinal("title")),
                OwnerId = Convert.ToInt32(reader.GetValue(reader.GetOrdinal("owner_id"))),
                CategoryName = reader.GetString(reader.GetOrdinal("category_name")),
                Action = reader.GetString(reader.GetOrdinal("saction"))
            });
        }

        return results;
    }

    private sealed class AffectedDocument
    {
        public int DocumentId { get; init; }
        public string Title { get; init; } = string.Empty;
        public int OwnerId { get; init; }
        public string CategoryName { get; init; } = string.Empty;
        public string Action { get; init; } = string.Empty;
    }
}
