using MC.DMS.Domain.Enums;
using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a multi-step approval request for a document.
/// </summary>
public class ApprovalRequest
{
    public int Id { get; private set; }
    public DocumentId DocumentId { get; private set; }
    public UserId SubmittedBy { get; private set; }
    public int CurrentStep { get; private set; }
    public int TotalSteps { get; private set; }
    public ApprovalStatus Status { get; private set; }
    public DateTime? SlaDeadline { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private ApprovalRequest() { }

    /// <summary>
    /// Creates a new ApprovalRequest with domain validation.
    /// </summary>
    public static ApprovalRequest Create(
        DocumentId documentId,
        UserId submittedBy,
        int totalSteps,
        DateTime? slaDeadline = null)
    {
        if (totalSteps <= 0)
            throw new ArgumentException("Total steps must be at least 1.", nameof(totalSteps));

        if (slaDeadline.HasValue && slaDeadline.Value <= DateTime.UtcNow)
            throw new ArgumentException("SLA deadline must be in the future.", nameof(slaDeadline));

        var now = DateTime.UtcNow;

        return new ApprovalRequest
        {
            Id = 0,
            DocumentId = documentId,
            SubmittedBy = submittedBy,
            CurrentStep = 1,
            TotalSteps = totalSteps,
            Status = ApprovalStatus.Pending,
            SlaDeadline = slaDeadline,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// Reconstitutes an ApprovalRequest from persistence.
    /// </summary>
    public static ApprovalRequest Reconstitute(
        int id, DocumentId documentId, UserId submittedBy,
        int currentStep, int totalSteps, ApprovalStatus status,
        DateTime? slaDeadline, DateTime createdAt, DateTime updatedAt)
    {
        return new ApprovalRequest
        {
            Id = id,
            DocumentId = documentId,
            SubmittedBy = submittedBy,
            CurrentStep = currentStep,
            TotalSteps = totalSteps,
            Status = status,
            SlaDeadline = slaDeadline,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }

    /// <summary>
    /// Advances to the next step. If all steps are complete, marks as Approved.
    /// </summary>
    public void AdvanceStep()
    {
        if (Status != ApprovalStatus.Pending)
            throw new InvalidOperationException(
                $"Cannot advance a request with status '{Status}'. Only Pending requests can be advanced.");

        if (CurrentStep >= TotalSteps)
        {
            Status = ApprovalStatus.Approved;
        }
        else
        {
            CurrentStep++;
        }

        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Rejects the approval request.
    /// </summary>
    public void Reject()
    {
        if (Status != ApprovalStatus.Pending)
            throw new InvalidOperationException(
                $"Cannot reject a request with status '{Status}'. Only Pending requests can be rejected.");

        Status = ApprovalStatus.Rejected;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Escalates the approval request (e.g., past SLA deadline).
    /// </summary>
    public void Escalate()
    {
        if (Status != ApprovalStatus.Pending)
            throw new InvalidOperationException(
                $"Cannot escalate a request with status '{Status}'. Only Pending requests can be escalated.");

        Status = ApprovalStatus.Escalated;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Returns true if the request has exceeded its SLA deadline.
    /// </summary>
    public bool IsPastSla => SlaDeadline.HasValue && DateTime.UtcNow > SlaDeadline.Value;
}
