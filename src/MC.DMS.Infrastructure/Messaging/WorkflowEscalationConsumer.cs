using MC.DMS.Domain.Events;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RabbitMQ.Client.Events;
using Serilog;

namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// Consumes workflow escalation events and processes them (notifies relevant approvers, updates workflow state).
/// Runs as a background hosted service.
/// </summary>
public sealed class WorkflowEscalationConsumer : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;

    protected override string QueueName => RabbitMqTopology.WorkflowEscalationQueue;
    protected override string DeadLetterQueueName => RabbitMqTopology.WorkflowEscalationDlq;
    protected override string[] BindingRoutingKeys => [RabbitMqTopology.WorkflowEscalatedRoutingKey];

    public WorkflowEscalationConsumer(
        IOptions<RabbitMqOptions> options,
        ILogger logger,
        IServiceScopeFactory scopeFactory)
        : base(options, logger.ForContext<WorkflowEscalationConsumer>())
    {
        _scopeFactory = scopeFactory;
    }

    protected override async Task HandleMessageAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var escalationEvent = DeserializeMessage<WorkflowEscalatedEvent>(ea.Body);
        if (escalationEvent is null)
        {
            Logger.Warning("Received null or invalid WorkflowEscalatedEvent message. Skipping.");
            return;
        }

        Logger.Information(
            "Processing WorkflowEscalatedEvent for approval request {ApprovalRequestId}, " +
            "escalated from step {FromStep} to step {ToStep}",
            escalationEvent.ApprovalRequestId,
            escalationEvent.EscalatedFromStep,
            escalationEvent.EscalatedToStep);

        await using var scope = _scopeFactory.CreateAsyncScope();

        // Notify the next-level approver about the escalation
        var notificationService = scope.ServiceProvider.GetService<INotificationService>();
        if (notificationService is not null)
        {
            try
            {
                var templateParams = new Dictionary<string, string>
                {
                    ["approvalRequestId"] = escalationEvent.ApprovalRequestId.ToString(),
                    ["documentId"] = escalationEvent.DocumentId.ToString(),
                    ["fromStep"] = escalationEvent.EscalatedFromStep.ToString(),
                    ["toStep"] = escalationEvent.EscalatedToStep.ToString(),
                    ["escalatedAt"] = escalationEvent.EscalatedAt.ToString("O")
                };

                // Look up the approver for the escalated step via workflow repository
                var workflowRepo = scope.ServiceProvider.GetService<IWorkflowRepository>();
                if (workflowRepo is not null)
                {
                    var steps = await workflowRepo.GetStepsByApprovalRequestIdAsync(
                        escalationEvent.ApprovalRequestId, ct);

                    var targetStep = steps.FirstOrDefault(s => s.StepNumber == escalationEvent.EscalatedToStep);
                    if (targetStep is not null)
                    {
                        await notificationService.SendAsync(
                            targetStep.ApproverId,
                            "in-app",
                            "workflow_escalation",
                            templateParams,
                            ct);

                        Logger.Information(
                            "Escalation notification sent to approver {ApproverId} for step {Step}",
                            targetStep.ApproverId, escalationEvent.EscalatedToStep);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex,
                    "Failed to send escalation notification for approval request {ApprovalRequestId}",
                    escalationEvent.ApprovalRequestId);
                // Don't re-throw — escalation processing is complete even without notification
            }
        }

        Logger.Information(
            "Finished processing escalation for approval request {ApprovalRequestId}",
            escalationEvent.ApprovalRequestId);
    }
}
