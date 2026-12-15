using MC.DMS.Domain.Enums;
using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a single step within a multi-step approval workflow.
/// </summary>
public class WorkflowStep
{
    public int Id { get; private set; }
    public Guid ApprovalRequestId { get; private set; }
    public int StepNumber { get; private set; }
    public UserId ApproverId { get; private set; }
    public ApprovalStatus Status { get; private set; }
    public string? Comments { get; private set; }
    public DateTime? ActedAt { get; private set; }

    private WorkflowStep() { }

    /// <summary>
    /// Creates a new WorkflowStep with domain validation.
    /// </summary>
    public static WorkflowStep Create(
        Guid approvalRequestId,
        int stepNumber,
        UserId approverId)
    {
        if (approvalRequestId == Guid.Empty)
            throw new ArgumentException("Approval request ID cannot be empty.", nameof(approvalRequestId));

        if (stepNumber <= 0)
            throw new ArgumentException("Step number must be a positive integer.", nameof(stepNumber));

        return new WorkflowStep
        {
            Id = 0,
            ApprovalRequestId = approvalRequestId,
            StepNumber = stepNumber,
            ApproverId = approverId,
            Status = ApprovalStatus.Pending,
            Comments = null,
            ActedAt = null
        };
    }

    /// <summary>
    /// Reconstitutes a WorkflowStep from persistence.
    /// </summary>
    public static WorkflowStep Reconstitute(
        int id, Guid approvalRequestId, int stepNumber,
        UserId approverId, ApprovalStatus status, string? comments, DateTime? actedAt)
    {
        return new WorkflowStep
        {
            Id = id,
            ApprovalRequestId = approvalRequestId,
            StepNumber = stepNumber,
            ApproverId = approverId,
            Status = status,
            Comments = comments,
            ActedAt = actedAt
        };
    }

    /// <summary>
    /// Approves this workflow step.
    /// </summary>
    public void Approve(string? comments = null)
    {
        if (Status != ApprovalStatus.Pending)
            throw new InvalidOperationException(
                $"Cannot approve a step with status '{Status}'. Only Pending steps can be approved.");

        Status = ApprovalStatus.Approved;
        Comments = comments?.Trim();
        ActedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Rejects this workflow step. Comments are mandatory on rejection.
    /// </summary>
    public void Reject(string comments)
    {
        if (Status != ApprovalStatus.Pending)
            throw new InvalidOperationException(
                $"Cannot reject a step with status '{Status}'. Only Pending steps can be rejected.");

        if (string.IsNullOrWhiteSpace(comments))
            throw new ArgumentException("Comments are mandatory when rejecting a workflow step.", nameof(comments));

        Status = ApprovalStatus.Rejected;
        Comments = comments.Trim();
        ActedAt = DateTime.UtcNow;
    }
}
