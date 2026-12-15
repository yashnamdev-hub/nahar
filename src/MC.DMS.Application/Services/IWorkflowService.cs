using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for all approval workflow operations.
/// </summary>
public interface IWorkflowService
{
    /// <summary>Submit a document for approval, creating the approval request and step chain.</summary>
    Task<Result<int>> SubmitForApprovalAsync(
        int documentId, int submittedBy, List<int> approverIds, DateTime? slaDeadline,
        CancellationToken ct = default);

    /// <summary>Approve the current workflow step. Advances to next step or marks document Active on final step.</summary>
    Task<Result> ApproveDocumentAsync(
        int approvalRequestId, int approverId, string? comments,
        CancellationToken ct = default);

    /// <summary>Reject the current workflow step. Sets document to PendingReview and notifies submitter.</summary>
    Task<Result> RejectDocumentAsync(
        int approvalRequestId, int approverId, string comments,
        CancellationToken ct = default);

    /// <summary>Bulk-approve multiple approval requests. Returns per-item success/failure map.</summary>
    Task<Result<BulkApproveResult>> BulkApproveAsync(
        List<int> approvalRequestIds, int approverId, string? comments,
        CancellationToken ct = default);

    /// <summary>Escalate a workflow that has exceeded its SLA deadline.</summary>
    Task<Result> EscalateWorkflowAsync(int approvalRequestId, CancellationToken ct = default);

    /// <summary>Get paged list of pending approvals assigned to the specified approver.</summary>
    Task<Result<PagedResult<PendingApprovalRecord>>> GetPendingApprovalsAsync(
        int approverId, PaginationParams pagination,
        CancellationToken ct = default);
}

/// <summary>Result of a bulk-approve operation.</summary>
public sealed record BulkApproveResult
{
    public int SucceededCount { get; init; }
    public int FailedCount { get; init; }
    public Dictionary<int, string> Failures { get; init; } = new();
}
