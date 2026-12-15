using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Extension methods for registering notification services (WhatsApp, Email, SignalR) into DI.
/// </summary>
public static class NotificationServiceRegistration
{
    /// <summary>
    /// Registers all notification services into the DI container.
    /// Configures HttpClient for WhatsApp, SMTP for email, and SignalR for in-app notifications.
    /// </summary>
    public static IServiceCollection AddNotificationServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Register typed HttpClient for WhatsApp Cloud API
        services.AddHttpClient<WhatsAppNotificationService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.Add("Accept", "application/json");
        });

        // Register email service as singleton (SmtpClient is reusable)
        services.AddSingleton<EmailNotificationService>();

        // Register SignalR for in-app notifications
        services.AddSignalR();
        services.AddScoped<InAppNotificationService>();

        // Register direct email service (uses EmailSettings config)
        services.AddScoped<DirectEmailService>();

        // Register Maytapi WhatsApp service (uses MaytapiWhatsApp config)
        services.AddScoped<MaytapiWhatsAppService>();

        // Register 2FA delivery service
        services.AddScoped<TwoFactorNotificationService>();

        // Register composite notification service implementing INotificationService
        services.AddScoped<INotificationService, CompositeNotificationService>();

        // Register WhatsApp webhook settings
        services.AddSingleton<IWhatsAppWebhookSettings, WhatsAppWebhookSettings>();

        return services;
    }
}
