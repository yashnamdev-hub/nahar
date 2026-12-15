using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements all approval workflow operations, consolidating the former
/// SubmitForApproval, Approve, Reject, BulkApprove, Escalate, and GetPendingApprovals handlers.
/// </summary>
public sealed class WorkflowService : IWorkflowService
{
    private readonly IWorkflowRepository _workflowRepository;
    private readonly IDocumentRepository _documentRepository;
    private readonly INotificationService _notificationService;
    private readonly IUnitOfWork _unitOfWork;

    public WorkflowService(
        IWorkflowRepository workflowRepository,
        IDocumentRepository documentRepository,
        INotificationService notificationService,
        IUnitOfWork unitOfWork)
    {
        _workflowRepository = workflowRepository;
        _documentRepository = documentRepository;
        _notificationService = notificationService;
        _unitOfWork = unitOfWork;
    }

    /// <inheritdoc/>
    public async Task<Result<int>> SubmitForApprovalAsync(
        int documentId, int submittedBy, List<int> approverIds, DateTime? slaDeadline,
        CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result<int>.Failure("Document not found.");

        await _unitOfWork.BeginAsync(ct);

        try
        {
            var approvalRequestId = await _workflowRepository.CreateApprovalRequestAsync(
                documentId, submittedBy, totalSteps: approverIds.Count,
                status: "Pending", slaDeadline: slaDeadline, ct);

            // Create workflow steps chain — one step per approver in order
            for (int i = 0; i < approverIds.Count; i++)
            {
                await _workflowRepository.CreateWorkflowStepAsync(
                    approvalRequestId, stepNumber: i + 1, approverId: approverIds[i], status: "Pending", ct);
            }

            await _unitOfWork.CommitAsync(ct);

            // Notify the first approver
            var firstApproverId = approverIds[0];
            var notificationData = new Dictionary<string, string>
            {
                ["documentTitle"] = document.Title,
                ["documentId"] = documentId.ToString(),
                ["approvalRequestId"] = approvalRequestId.ToString()
            };

            await _notificationService.SendAsync(firstApproverId, "InApp", "approval_request_assigned", notificationData, ct);
            await _notificationService.SendAsync(firstApproverId, "WhatsApp", "approval_request_assigned", notificationData, ct);

            return Result<int>.Success(approvalRequestId);
        }
        catch
        {
            await _unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Result> ApproveDocumentAsync(
        int approvalRequestId, int approverId, string? comments, CancellationToken ct = default)
    {
        var approvalRequest = await _workflowRepository.GetApprovalRequestByIdAsync(approvalRequestId, ct);
        if (approvalRequest is null)
            return Result.Failure("Approval request not found.");

        if (approvalRequest.Status != "Pending")
            return Result.Failure($"Cannot approve a request with status '{approvalRequest.Status}'. Only Pending requests can be approved.");

        var pendingStep = await _workflowRepository.GetPendingStepForApproverAsync(approverId, approvalRequestId, ct);
        if (pendingStep is null)
            return Result.Failure("You are not the assigned approver for the current step of this workflow.");

        if (pendingStep.StepNumber != approvalRequest.CurrentStep)
            return Result.Failure("It is not your turn to approve this workflow step.");

        await _unitOfWork.BeginAsync(ct);

        try
        {
            await _workflowRepository.UpdateWorkflowStepAsync(pendingStep.Id, "Approved", comments, ct);

            bool isFinalStep = approvalRequest.CurrentStep >= approvalRequest.TotalSteps;

            if (isFinalStep)
            {
                await _workflowRepository.UpdateApprovalRequestAsync(approvalRequestId, approvalRequest.CurrentStep, "Approved", ct);

                var document = await _documentRepository.GetByIdAsync(approvalRequest.DocumentId, ct);
                if (document is not null)
                {
                    var updatedDoc = document with { Status = "Active" };
                    await _documentRepository.UpdateAsync(updatedDoc, ct);
                }

                await _unitOfWork.CommitAsync(ct);

                await _notificationService.SendAsync(
                    approvalRequest.SubmittedBy, "InApp", "document_approved",
                    new Dictionary<string, string>
                    {
                        ["documentId"] = approvalRequest.DocumentId.ToString(),
                        ["approvalRequestId"] = approvalRequestId.ToString()
                    }, ct);
            }
            else
            {
                int nextStep = approvalRequest.CurrentStep + 1;
                await _workflowRepository.UpdateApprovalRequestAsync(approvalRequestId, nextStep, "Pending", ct);

                await _unitOfWork.CommitAsync(ct);

                var steps = await _workflowRepository.GetStepsByApprovalRequestIdAsync(approvalRequestId, ct);
                var nextStepRecord = steps.FirstOrDefault(s => s.StepNumber == nextStep);

                if (nextStepRecord is not null)
                {
                    var nextData = new Dictionary<string, string>
                    {
                        ["documentId"] = approvalRequest.DocumentId.ToString(),
                        ["approvalRequestId"] = approvalRequestId.ToString()
                    };

                    await _notificationService.SendAsync(nextStepRecord.ApproverId, "InApp", "approval_request_assigned", nextData, ct);
                    await _notificationService.SendAsync(nextStepRecord.ApproverId, "WhatsApp", "approval_request_assigned", nextData, ct);
                }
            }

            return Result.Success();
        }
        catch
        {
            await _unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Result> RejectDocumentAsync(
        int approvalRequestId, int approverId, string comments, CancellationToken ct = default)
    {
        var approvalRequest = await _workflowRepository.GetApprovalRequestByIdAsync(approvalRequestId, ct);
        if (approvalRequest is null)
            return Result.Failure("Approval request not found.");

        if (approvalRequest.Status != "Pending")
            return Result.Failure($"Cannot reject a request with status '{approvalRequest.Status}'. Only Pending requests can be rejected.");

        var pendingStep = await _workflowRepository.GetPendingStepForApproverAsync(approverId, approvalRequestId, ct);
        if (pendingStep is null)
            return Result.Failure("You are not the assigned approver for the current step of this workflow.");

        if (pendingStep.StepNumber != approvalRequest.CurrentStep)
            return Result.Failure("It is not your turn to act on this workflow step.");

        await _unitOfWork.BeginAsync(ct);

        try
        {
            await _workflowRepository.UpdateWorkflowStepAsync(pendingStep.Id, "Rejected", comments, ct);
            await _workflowRepository.UpdateApprovalRequestAsync(approvalRequestId, approvalRequest.CurrentStep, "Rejected", ct);

            var document = await _documentRepository.GetByIdAsync(approvalRequest.DocumentId, ct);
            if (document is not null)
            {
                var updatedDoc = document with { Status = "PendingReview" };
                await _documentRepository.UpdateAsync(updatedDoc, ct);
            }

            await _unitOfWork.CommitAsync(ct);

            var rejectionData = new Dictionary<string, string>
            {
                ["documentId"] = approvalRequest.DocumentId.ToString(),
                ["approvalRequestId"] = approvalRequestId.ToString(),
                ["comments"] = comments
            };

            await _notificationService.SendAsync(approvalRequest.SubmittedBy, "InApp", "document_rejected", rejectionData, ct);
            await _notificationService.SendAsync(approvalRequest.SubmittedBy, "WhatsApp", "document_rejected", rejectionData, ct);

            return Result.Success();
        }
        catch
        {
            await _unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Result<BulkApproveResult>> BulkApproveAsync(
        List<int> approvalRequestIds, int approverId, string? comments, CancellationToken ct = default)
    {
        var failures = new Dictionary<int, string>();
        int succeededCount = 0;

        foreach (var approvalRequestId in approvalRequestIds)
        {
            try
            {
                var result = await ApproveDocumentAsync(approvalRequestId, approverId, comments, ct);
                if (result.IsSuccess)
                    succeededCount++;
                else
                    failures[approvalRequestId] = result.Error!;
            }
            catch (Exception ex)
            {
                failures[approvalRequestId] = $"Unexpected error: {ex.Message}";
            }
        }

        return Result<BulkApproveResult>.Success(new BulkApproveResult
        {
            SucceededCount = succeededCount,
            FailedCount = failures.Count,
            Failures = failures
        });
    }

    /// <inheritdoc/>
    public async Task<Result> EscalateWorkflowAsync(int approvalRequestId, CancellationToken ct = default)
    {
        var approvalRequest = await _workflowRepository.GetApprovalRequestByIdAsync(approvalRequestId, ct);
        if (approvalRequest is null)
            return Result.Failure("Approval request not found.");

        if (approvalRequest.Status != "Pending")
            return Result.Failure($"Cannot escalate a request with status '{approvalRequest.Status}'. Only Pending requests can be escalated.");

        // Verify it's actually past SLA
        if (approvalRequest.SlaDeadline.HasValue && approvalRequest.SlaDeadline.Value > DateTime.UtcNow)
            return Result.Failure("Approval request has not yet exceeded its SLA deadline.");

        await _unitOfWork.BeginAsync(ct);

        try
        {
            var steps = await _workflowRepository.GetStepsByApprovalRequestIdAsync(approvalRequestId, ct);
            var currentStep = steps.FirstOrDefault(s => s.StepNumber == approvalRequest.CurrentStep && s.Status == "Pending");

            if (currentStep is not null)
                await _workflowRepository.UpdateWorkflowStepAsync(currentStep.Id, "Escalated", "Automatically escalated due to SLA breach.", ct);

            await _workflowRepository.UpdateApprovalRequestAsync(approvalRequestId, approvalRequest.CurrentStep, "Escalated", ct);

            await _unitOfWork.CommitAsync(ct);

            // Send escalation notifications
            if (currentStep is not null)
            {
                var reminderData = new Dictionary<string, string>
                {
                    ["approvalRequestId"] = approvalRequestId.ToString(),
                    ["documentId"] = approvalRequest.DocumentId.ToString()
                };

                await _notificationService.SendAsync(currentStep.ApproverId, "InApp", "workflow_escalated_reminder", reminderData, ct);
                await _notificationService.SendAsync(currentStep.ApproverId, "WhatsApp", "workflow_escalated_reminder", reminderData, ct);
            }

            await _notificationService.SendAsync(
                approvalRequest.SubmittedBy, "InApp", "workflow_escalated",
                new Dictionary<string, string>
                {
                    ["approvalRequestId"] = approvalRequestId.ToString(),
                    ["documentId"] = approvalRequest.DocumentId.ToString()
                }, ct);

            return Result.Success();
        }
        catch
        {
            await _unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Result<PagedResult<PendingApprovalRecord>>> GetPendingApprovalsAsync(
        int approverId, PaginationParams pagination, CancellationToken ct = default)
    {
        var result = await _workflowRepository.GetPendingApprovalsForUserAsync(approverId, pagination, ct);
        return Result<PagedResult<PendingApprovalRecord>>.Success(result);
    }
}
