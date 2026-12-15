using System.Text;
using System.Text.Json;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Serilog;

namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// Publishes domain events to RabbitMQ topic exchanges as JSON messages.
/// Implements <see cref="IEventPublisher"/> from the domain layer.
/// </summary>
public sealed class RabbitMqPublisher : IEventPublisher, IAsyncDisposable
{
    private readonly RabbitMqOptions _options;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;
    private bool _disposed;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public RabbitMqPublisher(IOptions<RabbitMqOptions> options, ILogger logger)
    {
        _options = options.Value;
        _logger = logger.ForContext<RabbitMqPublisher>();
    }

    /// <inheritdoc />
    public async Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default) where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var routingKey = RabbitMqTopology.GetRoutingKey<TEvent>();
        var body = JsonSerializer.SerializeToUtf8Bytes(domainEvent, JsonOptions);

        try
        {
            var channel = await EnsureChannelAsync(ct);

            var properties = new BasicProperties
            {
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
                MessageId = Guid.NewGuid().ToString("N"),
                Type = typeof(TEvent).Name,
                Headers = new Dictionary<string, object?>
                {
                    ["event-type"] = typeof(TEvent).FullName
                }
            };

            await channel.BasicPublishAsync(
                exchange: RabbitMqTopology.DomainEventsExchange,
                routingKey: routingKey,
                mandatory: false,
                basicProperties: properties,
                body: body,
                cancellationToken: ct);

            _logger.Information(
                "Published {EventType} to exchange '{Exchange}' with routing key '{RoutingKey}'",
                typeof(TEvent).Name, RabbitMqTopology.DomainEventsExchange, routingKey);
        }
        catch (Exception ex)
        {
            _logger.Error(ex,
                "Failed to publish {EventType} to RabbitMQ. Routing key: '{RoutingKey}'",
                typeof(TEvent).Name, routingKey);
            throw;
        }
    }

    private async Task<IChannel> EnsureChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true })
            return _channel;

        await _connectionLock.WaitAsync(ct);
        try
        {
            if (_channel is { IsOpen: true })
                return _channel;

            if (_connection is null or { IsOpen: false })
            {
                var factory = new ConnectionFactory
                {
                    HostName = _options.HostName,
                    Port = _options.Port,
                    UserName = _options.UserName,
                    Password = _options.Password,
                    VirtualHost = _options.VirtualHost,
                    AutomaticRecoveryEnabled = true,
                    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
                };

                _connection = await factory.CreateConnectionAsync(ct);
                _logger.Information("RabbitMQ connection established to {Host}:{Port}", _options.HostName, _options.Port);
            }

            _channel = await _connection.CreateChannelAsync(cancellationToken: ct);

            // Declare the topic exchange (idempotent)
            await _channel.ExchangeDeclareAsync(
                exchange: RabbitMqTopology.DomainEventsExchange,
                type: ExchangeType.Topic,
                durable: true,
                autoDelete: false,
                cancellationToken: ct);

            return _channel;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        if (_channel is not null)
        {
            await _channel.CloseAsync();
            _channel.Dispose();
        }

        if (_connection is not null)
        {
            await _connection.CloseAsync();
            _connection.Dispose();
        }

        _connectionLock.Dispose();
    }
}
