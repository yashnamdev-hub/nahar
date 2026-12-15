using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Sends WhatsApp messages via Maytapi API.
/// Configuration is read from MaytapiWhatsApp section in appsettings.json.
/// </summary>
public sealed class MaytapiWhatsAppService
{
    private readonly IConfiguration _configuration;

    public MaytapiWhatsAppService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>
    /// Sends a text message to the specified phone number via Maytapi WhatsApp API.
    /// </summary>
    /// <param name="mobileNumber">Recipient phone number (with country code, e.g. 919876543210)</param>
    /// <param name="message">Text message content</param>
    /// <returns>True if message sent successfully, false otherwise</returns>
    public async Task<bool> SendWhatsAppMessageAsync(string mobileNumber, string message)
    {
        try
        {
            var apiKey = _configuration["MaytapiWhatsApp:ApiKey"];
            var productId = _configuration["MaytapiWhatsApp:ProductId"];
            var phoneId = _configuration["MaytapiWhatsApp:PhoneId"];
            var baseUrl = _configuration["MaytapiWhatsApp:BaseUrl"] ?? "https://api.maytapi.com/api";

            if (string.IsNullOrEmpty(apiKey) ||
                string.IsNullOrEmpty(productId) ||
                string.IsNullOrEmpty(phoneId))
            {
                return false;
            }

            var body = new
            {
                to_number = mobileNumber,
                type = "text",
                message = message,
                typing = "typing",
                duration = 3
            };

            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("x-maytapi-key", apiKey);

                var content = new StringContent(
                    JsonSerializer.Serialize(body),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync(
                    $"{baseUrl}/{productId}/{phoneId}/sendMessage",
                    content
                );

                return response.IsSuccessStatusCode;
            }
        }
        catch
        {
            return false;
        }
    }
}
