namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// Configuration options for RabbitMQ connection and topology.
/// Bound from the "RabbitMQ" configuration section.
/// </summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";

    public string HostName { get; set; } = "localhost";
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public int Port { get; set; } = 5672;
    public ushort PrefetchCount { get; set; } = 10;
    public int RetryCount { get; set; } = 3;
    public int RetryDelayMs { get; set; } = 1000;
}
