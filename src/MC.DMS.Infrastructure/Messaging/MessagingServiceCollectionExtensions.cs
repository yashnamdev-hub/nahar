using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// Extension methods for registering RabbitMQ messaging services into the DI container.
/// </summary>
public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Registers RabbitMQ publisher and consumer hosted services.
    /// Reads configuration from the "RabbitMQ" section.
    /// When RabbitMQ:Enabled is false (or absent), registers a no-op publisher
    /// so the app can run without RabbitMQ infrastructure.
    /// </summary>
    public static IServiceCollection AddRabbitMqMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var enabled = configuration.GetValue<bool>("RabbitMQ:Enabled", false);

        if (!enabled)
        {
            // Register a no-op event publisher when RabbitMQ is disabled
            services.AddSingleton<IEventPublisher, NoOpEventPublisher>();
            return services;
        }

        // Bind configuration
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));

        // Register publisher — singleton (maintains a persistent connection)
        services.AddSingleton<RabbitMqPublisher>();
        services.AddSingleton<IEventPublisher>(sp => sp.GetRequiredService<RabbitMqPublisher>());

        // Register consumers as hosted background services
        services.AddHostedService<DocumentUploadedConsumer>();
        services.AddHostedService<NotificationConsumer>();
        services.AddHostedService<WorkflowEscalationConsumer>();

        return services;
    }
}
