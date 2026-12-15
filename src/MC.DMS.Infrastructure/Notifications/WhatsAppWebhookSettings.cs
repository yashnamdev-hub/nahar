using MC.DMS.Application.Services;
using Microsoft.Extensions.Configuration;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Reads WhatsApp webhook settings from IConfiguration.
/// </summary>
public sealed class WhatsAppWebhookSettings : IWhatsAppWebhookSettings
{
    public string? AppSecret { get; }

    public WhatsAppWebhookSettings(IConfiguration configuration)
    {
        AppSecret = configuration["WhatsApp:AppSecret"];
    }
}
