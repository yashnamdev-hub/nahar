using MC.DMS.Domain.Interfaces;
using Serilog;

namespace MC.DMS.Infrastructure.BackgroundJobs;

/// <summary>
/// Hourly background job that finds approval requests past their SLA deadline
/// and triggers escalation to the next-level approver with reminder notifications.
/// </summary>
public sealed class WorkflowEscalationJob
{
    private readonly IWorkflowRepository _workflowRepository;
    private readonly INotificationService _notificationService;
    private readonly ILogger _logger;

    public WorkflowEscalationJob(
        IWorkflowRepository workflowRepository,
        INotificationService notificationService,
        ILogger logger)
    {
        _workflowRepository = workflowRepository;
        _notificationService = notificationService;
        _logger = logger;
    }

    /// <summary>
    /// Finds pending approval requests past SLA deadline and escalates them.
    /// Scheduled to run hourly.
    /// </summary>
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        _logger.Information("WorkflowEscalationJob started.");

        try
        {
            var overdueRequests = await _workflowRepository.GetPendingBySlaDeadlineAsync(ct);

            if (overdueRequests.Count == 0)
            {
                _logger.Information("WorkflowEscalationJob: No overdue approval requests found.");
                return;
            }

            _logger.Information("WorkflowEscalationJob: Found {Count} overdue approval requests.",
                overdueRequests.Count);

            var escalatedCount = 0;

            foreach (var request in overdueRequests)
            {
                try
                {
                    // Get the workflow steps for this request
                    var steps = await _workflowRepository.GetStepsByApprovalRequestIdAsync(request.Id, ct);
                    var currentStep = steps.FirstOrDefault(s => s.StepNumber == request.CurrentStep);

                    if (currentStep is null || currentStep.Status != "pending")
                        continue;

                    // Mark current step as skipped due to escalation
                    await _workflowRepository.UpdateWorkflowStepAsync(
                        currentStep.Id,
                        "skipped",
                        "Auto-escalated due to SLA breach",
                        ct);

                    // If there is a next step, advance to it
                    if (request.CurrentStep < request.TotalSteps)
                    {
                        var nextStepNumber = request.CurrentStep + 1;
                        await _workflowRepository.UpdateApprovalRequestAsync(
                            request.Id,
                            nextStepNumber,
                            "escalated",
                            ct);

                        // Notify the next approver
                        var nextStep = steps.FirstOrDefault(s => s.StepNumber == nextStepNumber);
                        if (nextStep is not null)
                        {
                            await _notificationService.SendAsync(
                                nextStep.ApproverId,
                                "email",
                                "workflow_escalation",
                                new Dictionary<string, string>
                                {
                                    ["document_id"] = request.DocumentId.ToString(),
                                    ["request_id"] = request.Id.ToString(),
                                    ["reason"] = "SLA deadline exceeded"
                                },
                                ct);
                        }
                    }
                    else
                    {
                        // No more steps available — mark as escalated at final level
                        await _workflowRepository.UpdateApprovalRequestAsync(
                            request.Id,
                            request.CurrentStep,
                            "escalated",
                            ct);
                    }

                    // Notify the original submitter about the escalation
                    await _notificationService.SendAsync(
                        request.SubmittedBy,
                        "in_app",
                        "workflow_escalated_submitter",
                        new Dictionary<string, string>
                        {
                            ["document_id"] = request.DocumentId.ToString(),
                            ["request_id"] = request.Id.ToString()
                        },
                        ct);

                    escalatedCount++;
                }
                catch (Exception ex)
                {
                    _logger.Warning(ex,
                        "Failed to escalate approval request {RequestId}.", request.Id);
                }
            }

            _logger.Information(
                "WorkflowEscalationJob completed. Escalated {EscalatedCount}/{TotalCount} requests.",
                escalatedCount, overdueRequests.Count);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "WorkflowEscalationJob failed.");
            throw;
        }
    }
}
