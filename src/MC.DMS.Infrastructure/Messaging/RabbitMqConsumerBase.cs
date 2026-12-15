using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Serilog;

namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// Base class for RabbitMQ consumers that run as hosted background services.
/// Handles connection lifecycle, channel setup, dead-letter queue declaration, and message acknowledgment.
/// </summary>
public abstract class RabbitMqConsumerBase : BackgroundService
{
    private readonly RabbitMqOptions _options;
    protected readonly ILogger Logger;
    private IConnection? _connection;
    private IChannel? _channel;

    protected abstract string QueueName { get; }
    protected abstract string DeadLetterQueueName { get; }
    protected abstract string[] BindingRoutingKeys { get; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    protected RabbitMqConsumerBase(IOptions<RabbitMqOptions> options, ILogger logger)
    {
        _options = options.Value;
        Logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stoppingToken.Register(() =>
            Logger.Information("Consumer {Queue} is stopping...", QueueName));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await InitializeAsync(stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(_channel!);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    try
                    {
                        await HandleMessageAsync(ea, stoppingToken);
                        await _channel!.BasicAckAsync(ea.DeliveryTag, multiple: false, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, "Error processing message from {Queue}. Delivery tag: {DeliveryTag}",
                            QueueName, ea.DeliveryTag);

                        // Reject and route to dead-letter queue (no requeue)
                        await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                    }
                };

                await _channel!.BasicConsumeAsync(
                    queue: QueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                Logger.Information("Consumer started listening on queue '{Queue}'", QueueName);

                // Keep running until cancellation
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Graceful shutdown
                break;
            }
            catch (Exception ex)
            {
                Logger.Warning("RabbitMQ consumer for '{Queue}' could not connect to broker ({Message}). Retrying in 30 seconds...", QueueName, ex.Message);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Process the received message. Implement in derived classes.
    /// </summary>
    protected abstract Task HandleMessageAsync(BasicDeliverEventArgs ea, CancellationToken ct);

    /// <summary>
    /// Deserializes a message body to the specified type.
    /// </summary>
    protected T? DeserializeMessage<T>(ReadOnlyMemory<byte> body) where T : class
    {
        return JsonSerializer.Deserialize<T>(body.Span, JsonOptions);
    }

    private async Task InitializeAsync(CancellationToken ct)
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
        _channel = await _connection.CreateChannelAsync(cancellationToken: ct);

        // Set prefetch count for fair dispatch
        await _channel.BasicQosAsync(prefetchSize: 0, prefetchCount: _options.PrefetchCount, global: false, cancellationToken: ct);

        // Declare dead-letter exchange
        await _channel.ExchangeDeclareAsync(
            exchange: RabbitMqTopology.DeadLetterExchange,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        // Declare main exchange (topic)
        await _channel.ExchangeDeclareAsync(
            exchange: RabbitMqTopology.DomainEventsExchange,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        // Declare dead-letter queue
        await _channel.QueueDeclareAsync(
            queue: DeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        // Bind DLQ to dead-letter exchange with the main queue name as routing key
        await _channel.QueueBindAsync(
            queue: DeadLetterQueueName,
            exchange: RabbitMqTopology.DeadLetterExchange,
            routingKey: QueueName,
            cancellationToken: ct);

        // Declare main queue with dead-letter routing
        var queueArgs = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = RabbitMqTopology.DeadLetterExchange,
            ["x-dead-letter-routing-key"] = QueueName
        };

        await _channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: queueArgs,
            cancellationToken: ct);

        // Bind queue to exchange with configured routing keys
        foreach (var routingKey in BindingRoutingKeys)
        {
            await _channel.QueueBindAsync(
                queue: QueueName,
                exchange: RabbitMqTopology.DomainEventsExchange,
                routingKey: routingKey,
                cancellationToken: ct);
        }

        Logger.Information(
            "Initialized consumer for queue '{Queue}' with bindings: [{Bindings}]",
            QueueName, string.Join(", ", BindingRoutingKeys));
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        Logger.Information("Stopping consumer for queue '{Queue}'", QueueName);

        if (_channel is { IsOpen: true })
        {
            await _channel.CloseAsync(cancellationToken);
            _channel.Dispose();
        }

        if (_connection is { IsOpen: true })
        {
            await _connection.CloseAsync(cancellationToken);
            _connection.Dispose();
        }

        await base.StopAsync(cancellationToken);
    }
}
