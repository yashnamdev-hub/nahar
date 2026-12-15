using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for approval_requests and workflow_steps using stored procedures.
/// Requirements: 14.1
/// </summary>
public sealed class WorkflowRepository : IWorkflowRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public WorkflowRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    // ========================
    // Approval Requests
    // ========================

    public async Task<ApprovalRequestRecord?> GetApprovalRequestByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_request_get_by_id", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapApprovalRequest(reader);
        }

        return null;
    }

    public async Task<PagedResult<ApprovalRequestRecord>> GetApprovalRequestsPagedAsync(
        PaginationParams pagination,
        string? status = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Count
        await using var countCmd = new SqlCommand("sp_workflow_request_count_paged", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@status", SqlDbType.NVarChar, 50) { Value = (object?)status ?? DBNull.Value });
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<ApprovalRequestRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        // Data
        await using var cmd = new SqlCommand("sp_workflow_request_get_paged", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@status", SqlDbType.NVarChar, 50) { Value = (object?)status ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<ApprovalRequestRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(MapApprovalRequest(reader));
        }

        return new PagedResult<ApprovalRequestRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<IReadOnlyList<ApprovalRequestRecord>> GetPendingBySlaDeadlineAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[wkf].[sp_WF_GetPendingSLA]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        var results = new List<ApprovalRequestRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var docIdOrdinal = GetColumnOrdinal(reader, "iDocId", "udocument_id", "uid") ?? 0;
            var subByOrdinal = GetColumnOrdinal(reader, "iSubmittedBy", "usubmitted_by") ?? 1;
            var currStepOrdinal = GetColumnOrdinal(reader, "iCurrentStep", "icurrent_step") ?? 2;
            var totStepsOrdinal = GetColumnOrdinal(reader, "iTotalSteps", "itotal_steps") ?? 3;
            var statusOrdinal = GetColumnOrdinal(reader, "sStatus", "sstatus") ?? 4;
            var slaOrdinal = GetColumnOrdinal(reader, "dtSlaDeadline", "dtsla_deadline");
            var createdOrdinal = GetColumnOrdinal(reader, "dtCreatedDate", "dtcreated_at");
            var updatedOrdinal = GetColumnOrdinal(reader, "dtUpdatedDate", "dtupdated_at");

            results.Add(new ApprovalRequestRecord
            {
                Id = reader.GetInt32(docIdOrdinal),
                DocumentId = reader.GetInt32(docIdOrdinal),
                SubmittedBy = reader.GetInt32(subByOrdinal),
                CurrentStep = reader.GetInt32(currStepOrdinal),
                TotalSteps = reader.GetInt32(totStepsOrdinal),
                Status = reader.GetString(statusOrdinal),
                SlaDeadline = slaOrdinal.HasValue && !reader.IsDBNull(slaOrdinal.Value) ? reader.GetDateTime(slaOrdinal.Value) : null,
                CreatedAt = createdOrdinal.HasValue && !reader.IsDBNull(createdOrdinal.Value) ? reader.GetDateTime(createdOrdinal.Value) : DateTime.UtcNow,
                UpdatedAt = updatedOrdinal.HasValue && !reader.IsDBNull(updatedOrdinal.Value) ? reader.GetDateTime(updatedOrdinal.Value) : DateTime.UtcNow
            });
        }

        return results;
    }

    public async Task<int> CreateApprovalRequestAsync(
        int documentId,
        int submittedBy,
        int totalSteps,
        string status,
        DateTime? slaDeadline,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_request_insert", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@documentId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@submittedBy", SqlDbType.Int) { Value = submittedBy });
        cmd.Parameters.Add(new SqlParameter("@totalSteps", SqlDbType.Int) { Value = totalSteps });
        cmd.Parameters.Add(new SqlParameter("@status", SqlDbType.NVarChar, 50) { Value = status });
        cmd.Parameters.Add(new SqlParameter("@slaDeadline", SqlDbType.DateTime2) { Value = (object?)slaDeadline ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<bool> UpdateApprovalRequestAsync(int id, int currentStep, string status, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_request_update", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@currentStep", SqlDbType.Int) { Value = currentStep });
        cmd.Parameters.Add(new SqlParameter("@status", SqlDbType.NVarChar, 50) { Value = status });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> DeleteApprovalRequestAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_request_delete", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    // ========================
    // Workflow Steps
    // ========================

    public async Task<IReadOnlyList<WorkflowStepRecord>> GetStepsByApprovalRequestIdAsync(int approvalRequestId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_step_get_by_request_id", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@approvalRequestId", SqlDbType.Int) { Value = approvalRequestId });

        var results = new List<WorkflowStepRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(MapWorkflowStep(reader));
        }

        return results;
    }

    public async Task<int> CreateWorkflowStepAsync(
        int approvalRequestId,
        int stepNumber,
        int approverId,
        string status,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_step_insert", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@approvalRequestId", SqlDbType.Int) { Value = approvalRequestId });
        cmd.Parameters.Add(new SqlParameter("@stepNumber", SqlDbType.Int) { Value = stepNumber });
        cmd.Parameters.Add(new SqlParameter("@approverId", SqlDbType.Int) { Value = approverId });
        cmd.Parameters.Add(new SqlParameter("@status", SqlDbType.NVarChar, 50) { Value = status });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<bool> UpdateWorkflowStepAsync(int id, string status, string? comments, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_step_update", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@status", SqlDbType.NVarChar, 50) { Value = status });
        cmd.Parameters.Add(new SqlParameter("@comments", SqlDbType.NVarChar, -1) { Value = (object?)comments ?? DBNull.Value });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<WorkflowStepRecord?> GetPendingStepAsync(int approvalRequestId, int stepNumber, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_step_get_pending", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@approvalRequestId", SqlDbType.Int) { Value = approvalRequestId });
        cmd.Parameters.Add(new SqlParameter("@stepNumber", SqlDbType.Int) { Value = stepNumber });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapWorkflowStep(reader);
        }

        return null;
    }

    public async Task<WorkflowStepRecord?> GetPendingStepForApproverAsync(int approverId, int approvalRequestId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_workflow_step_get_pending_for_approver", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@approverId", SqlDbType.Int) { Value = approverId });
        cmd.Parameters.Add(new SqlParameter("@approvalRequestId", SqlDbType.Int) { Value = approvalRequestId });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapWorkflowStep(reader);
        }

        return null;
    }

    public async Task<PagedResult<PendingApprovalRecord>> GetPendingApprovalsForUserAsync(int approverId, PaginationParams pagination, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Count
        await using var countCmd = new SqlCommand("sp_workflow_get_pending_approvals_count", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@approverId", SqlDbType.Int) { Value = approverId });
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<PendingApprovalRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        // Data
        await using var cmd = new SqlCommand("sp_workflow_get_pending_approvals_paged", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@approverId", SqlDbType.Int) { Value = approverId });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<PendingApprovalRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var slaOrdinal = reader.GetOrdinal("dtsla_deadline");
            items.Add(new PendingApprovalRecord
            {
                ApprovalRequestId = reader.GetInt32(reader.GetOrdinal("uapproval_request_id")),
                DocumentId = reader.GetInt32(reader.GetOrdinal("udocument_id")),
                DocumentTitle = reader.GetString(reader.GetOrdinal("sdocument_title")),
                SubmittedBy = reader.GetInt32(reader.GetOrdinal("usubmitted_by")),
                SubmittedByName = reader.GetString(reader.GetOrdinal("ssubmitted_by_name")),
                StepNumber = reader.GetInt32(reader.GetOrdinal("istep_number")),
                TotalSteps = reader.GetInt32(reader.GetOrdinal("itotal_steps")),
                SlaDeadline = reader.IsDBNull(slaOrdinal) ? null : reader.GetDateTime(slaOrdinal),
                CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at"))
            });
        }

        return new PagedResult<PendingApprovalRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    // ========================
    // Mappers
    // ========================

    private static ApprovalRequestRecord MapApprovalRequest(DbDataReader reader)
    {
        var slaOrdinal = reader.GetOrdinal("dtsla_deadline");
        return new ApprovalRequestRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("uid")),
            DocumentId = reader.GetInt32(reader.GetOrdinal("udocument_id")),
            SubmittedBy = reader.GetInt32(reader.GetOrdinal("usubmitted_by")),
            CurrentStep = reader.GetInt32(reader.GetOrdinal("icurrent_step")),
            TotalSteps = reader.GetInt32(reader.GetOrdinal("itotal_steps")),
            Status = reader.GetString(reader.GetOrdinal("sstatus")),
            SlaDeadline = reader.IsDBNull(slaOrdinal) ? null : reader.GetDateTime(slaOrdinal),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
        };
    }

    private static WorkflowStepRecord MapWorkflowStep(DbDataReader reader)
    {
        var commentsOrdinal = reader.GetOrdinal("tcomments");
        var actedAtOrdinal = reader.GetOrdinal("dtacted_at");
        return new WorkflowStepRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("uid")),
            ApprovalRequestId = reader.GetInt32(reader.GetOrdinal("uapproval_request_id")),
            StepNumber = reader.GetInt32(reader.GetOrdinal("istep_number")),
            ApproverId = reader.GetInt32(reader.GetOrdinal("uapprover_id")),
            Status = reader.GetString(reader.GetOrdinal("sstatus")),
            Comments = reader.IsDBNull(commentsOrdinal) ? null : reader.GetString(commentsOrdinal),
            ActedAt = reader.IsDBNull(actedAtOrdinal) ? null : reader.GetDateTime(actedAtOrdinal)
        };
    }

    private static int? GetColumnOrdinal(DbDataReader reader, params string[] columnNames)
    {
        for (int i = 0; i < reader.FieldCount; i++)
        {
            var name = reader.GetName(i);
            foreach (var col in columnNames)
            {
                if (string.Equals(name, col, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }
        return null;
    }
}
