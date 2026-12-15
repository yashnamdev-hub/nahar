using MC.DMS.Domain.Interfaces;

namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// No-op event publisher used when RabbitMQ is disabled.
/// Silently discards all published events.
/// </summary>
public sealed class NoOpEventPublisher : IEventPublisher
{
    public Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default) where TEvent : class
    {
        return Task.CompletedTask;
    }
}
