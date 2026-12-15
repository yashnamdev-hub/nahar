namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// Centralized constants for RabbitMQ exchange, queue, and routing key names.
/// All topology is declared here to avoid magic strings across consumers/publishers.
/// </summary>
public static class RabbitMqTopology
{
    // === Exchanges ===
    public const string DomainEventsExchange = "mc.dms.domain-events";
    public const string DeadLetterExchange = "mc.dms.dead-letter";

    // === Queues ===
    public const string DocumentUploadedQueue = "mc.dms.document-uploaded";
    public const string NotificationQueue = "mc.dms.notifications";
    public const string WorkflowEscalationQueue = "mc.dms.workflow-escalation";

    // === Dead-letter Queues ===
    public const string DocumentUploadedDlq = "mc.dms.document-uploaded.dlq";
    public const string NotificationDlq = "mc.dms.notifications.dlq";
    public const string WorkflowEscalationDlq = "mc.dms.workflow-escalation.dlq";

    // === Routing Keys ===
    public const string DocumentUploadedRoutingKey = "document.uploaded";
    public const string DocumentApprovedRoutingKey = "document.approved";
    public const string DocumentRejectedRoutingKey = "document.rejected";
    public const string DocumentDeletedRoutingKey = "document.deleted";
    public const string WorkflowEscalatedRoutingKey = "workflow.escalated";
    public const string UserLockedRoutingKey = "user.locked";
    public const string NotificationRoutingKey = "notification.#";

    /// <summary>
    /// Maps a domain event type to its corresponding routing key.
    /// </summary>
    public static string GetRoutingKey<TEvent>() where TEvent : class
    {
        var typeName = typeof(TEvent).Name;
        return typeName switch
        {
            "DocumentUploadedEvent" => DocumentUploadedRoutingKey,
            "DocumentApprovedEvent" => DocumentApprovedRoutingKey,
            "DocumentRejectedEvent" => DocumentRejectedRoutingKey,
            "DocumentDeletedEvent" => DocumentDeletedRoutingKey,
            "WorkflowEscalatedEvent" => WorkflowEscalatedRoutingKey,
            "UserLockedEvent" => UserLockedRoutingKey,
            _ => $"event.{typeName.Replace("Event", "").ToLowerInvariant()}"
        };
    }
}
