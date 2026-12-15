using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for approval requests and workflow steps.
/// </summary>
public interface IWorkflowRepository
{
    // Approval Requests
    Task<ApprovalRequestRecord?> GetApprovalRequestByIdAsync(int id, CancellationToken ct = default);

    Task<PagedResult<ApprovalRequestRecord>> GetApprovalRequestsPagedAsync(
        PaginationParams pagination,
        string? status = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<ApprovalRequestRecord>> GetPendingBySlaDeadlineAsync(CancellationToken ct = default);

    Task<int> CreateApprovalRequestAsync(
        int documentId,
        int submittedBy,
        int totalSteps,
        string status,
        DateTime? slaDeadline,
        CancellationToken ct = default);

    Task<bool> UpdateApprovalRequestAsync(int id, int currentStep, string status, CancellationToken ct = default);

    Task<bool> DeleteApprovalRequestAsync(int id, CancellationToken ct = default);

    // Workflow Steps
    Task<IReadOnlyList<WorkflowStepRecord>> GetStepsByApprovalRequestIdAsync(int approvalRequestId, CancellationToken ct = default);

    Task<int> CreateWorkflowStepAsync(int approvalRequestId, int stepNumber, int approverId, string status, CancellationToken ct = default);

    Task<bool> UpdateWorkflowStepAsync(int id, string status, string? comments, CancellationToken ct = default);

    Task<WorkflowStepRecord?> GetPendingStepForApproverAsync(int approverId, int approvalRequestId, CancellationToken ct = default);

    Task<PagedResult<PendingApprovalRecord>> GetPendingApprovalsForUserAsync(int approverId, PaginationParams pagination, CancellationToken ct = default);
}

/// <summary>
/// Lightweight approval request record returned from the repository layer.
/// </summary>
public sealed record ApprovalRequestRecord
{
    public int Id { get; init; }
    public int DocumentId { get; init; }
    public int SubmittedBy { get; init; }
    public int CurrentStep { get; init; }
    public int TotalSteps { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTime? SlaDeadline { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>
/// Lightweight workflow step record returned from the repository layer.
/// </summary>
public sealed record WorkflowStepRecord
{
    public int Id { get; init; }
    public int ApprovalRequestId { get; init; }
    public int StepNumber { get; init; }
    public int ApproverId { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? Comments { get; init; }
    public DateTime? ActedAt { get; init; }
}

/// <summary>
/// Lightweight record representing a pending approval item for a specific approver.
/// </summary>
public sealed record PendingApprovalRecord
{
    /// <summary>Approval request ID.</summary>
    public int ApprovalRequestId { get; init; }

    /// <summary>Document ID under review.</summary>
    public int DocumentId { get; init; }

    /// <summary>Document title.</summary>
    public string DocumentTitle { get; init; } = string.Empty;

    /// <summary>User who submitted the document.</summary>
    public int SubmittedBy { get; init; }

    /// <summary>Full name of the submitter.</summary>
    public string SubmittedByName { get; init; } = string.Empty;

    /// <summary>The step number this approver is assigned to.</summary>
    public int StepNumber { get; init; }

    /// <summary>Total steps in the approval chain.</summary>
    public int TotalSteps { get; init; }

    /// <summary>SLA deadline for this approval (if configured).</summary>
    public DateTime? SlaDeadline { get; init; }

    /// <summary>When the approval request was created.</summary>
    public DateTime CreatedAt { get; init; }
}
