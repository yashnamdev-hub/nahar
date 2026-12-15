using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RabbitMQ.Client.Events;
using Serilog;

namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// Consumes queued notification messages and dispatches them via WhatsApp, email, or in-app channels.
/// Runs as a background hosted service.
/// </summary>
public sealed class NotificationConsumer : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;

    protected override string QueueName => RabbitMqTopology.NotificationQueue;
    protected override string DeadLetterQueueName => RabbitMqTopology.NotificationDlq;
    protected override string[] BindingRoutingKeys =>
    [
        RabbitMqTopology.DocumentApprovedRoutingKey,
        RabbitMqTopology.DocumentRejectedRoutingKey,
        RabbitMqTopology.UserLockedRoutingKey,
        RabbitMqTopology.NotificationRoutingKey
    ];

    public NotificationConsumer(
        IOptions<RabbitMqOptions> options,
        ILogger logger,
        IServiceScopeFactory scopeFactory)
        : base(options, logger.ForContext<NotificationConsumer>())
    {
        _scopeFactory = scopeFactory;
    }

    protected override async Task HandleMessageAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var routingKey = ea.RoutingKey;
        var eventType = ea.BasicProperties?.Type ?? "Unknown";

        Logger.Information(
            "Processing notification event. Type: {EventType}, RoutingKey: {RoutingKey}",
            eventType, routingKey);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();

        var message = DeserializeMessage<NotificationMessage>(ea.Body);
        if (message is null)
        {
            Logger.Warning("Received null or invalid notification message. Skipping.");
            return;
        }

        var result = await notificationService.SendAsync(
            message.UserId,
            message.Channel,
            message.TemplateName,
            message.TemplateParams,
            ct);

        if (result.IsSuccess)
        {
            Logger.Information(
                "Notification sent successfully to user {UserId} via {Channel}. ExternalId: {ExternalId}",
                message.UserId, message.Channel, result.ExternalMessageId);
        }
        else
        {
            Logger.Warning(
                "Notification delivery failed for user {UserId} via {Channel}. Error: {Error}",
                message.UserId, message.Channel, result.ErrorMessage);

            // Throw to trigger dead-letter routing for retry
            throw new InvalidOperationException(
                $"Notification delivery failed: {result.ErrorMessage}");
        }
    }
}

/// <summary>
/// Message payload for queued notifications.
/// </summary>
public sealed record NotificationMessage(
    int UserId,
    string Channel,
    string TemplateName,
    Dictionary<string, string> TemplateParams);
