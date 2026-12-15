namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Contract for publishing domain events to the message broker (RabbitMQ).
/// </summary>
public interface IEventPublisher
{
    /// <summary>
    /// Publishes a domain event to the message broker for async processing.
    /// </summary>
    Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default) where TEvent : class;
}
