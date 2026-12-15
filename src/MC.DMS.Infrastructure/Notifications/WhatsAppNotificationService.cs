using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Sends notifications via Meta WhatsApp Cloud API.
/// Uses template-based messaging for compliance with WhatsApp Business rules.
/// </summary>
public sealed class WhatsAppNotificationService
{
    private readonly HttpClient _httpClient;
    private readonly string _phoneNumberId;
    private readonly string _accessToken;
    private readonly ILogger _logger;

    private const string BaseUrl = "https://graph.facebook.com/v18.0";

    public WhatsAppNotificationService(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger logger)
    {
        _httpClient = httpClient;
        _phoneNumberId = configuration["WhatsApp:PhoneNumberId"]
            ?? throw new InvalidOperationException("WhatsApp:PhoneNumberId configuration is required.");
        _accessToken = configuration["WhatsApp:AccessToken"]
            ?? throw new InvalidOperationException("WhatsApp:AccessToken configuration is required.");
        _logger = logger;
    }

    /// <summary>
    /// Sends a WhatsApp message to the specified phone number using a template.
    /// </summary>
    public async Task<WhatsAppSendResult> SendMessageAsync(
        string recipientPhone,
        string templateName,
        IDictionary<string, string> templateParams,
        CancellationToken ct = default)
    {
        var url = $"{BaseUrl}/{_phoneNumberId}/messages";

        var components = new List<object>();
        if (templateParams.Count > 0)
        {
            var parameters = templateParams.Select(kvp => new
            {
                type = "text",
                text = kvp.Value
            }).ToArray();

            components.Add(new
            {
                type = "body",
                parameters
            });
        }

        var payload = new
        {
            messaging_product = "whatsapp",
            to = recipientPhone,
            type = "template",
            template = new
            {
                name = templateName,
                language = new { code = "en" },
                components
            }
        };

        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _accessToken);

        try
        {
            var response = await _httpClient.SendAsync(request, ct);
            var responseBody = await response.Content.ReadAsStringAsync(ct);

            if (response.IsSuccessStatusCode)
            {
                var result = JsonSerializer.Deserialize<WhatsAppApiResponse>(responseBody);
                var messageId = result?.Messages?.FirstOrDefault()?.Id;

                _logger.Information(
                    "WhatsApp message sent successfully to {Recipient}, MessageId: {MessageId}",
                    MaskPhone(recipientPhone), messageId);

                return new WhatsAppSendResult(true, messageId, null);
            }

            _logger.Warning(
                "WhatsApp API returned {StatusCode} for recipient {Recipient}: {Response}",
                (int)response.StatusCode, MaskPhone(recipientPhone), responseBody);

            return new WhatsAppSendResult(false, null, $"API returned {(int)response.StatusCode}: {responseBody}");
        }
        catch (HttpRequestException ex)
        {
            _logger.Error(ex, "HTTP error sending WhatsApp message to {Recipient}", MaskPhone(recipientPhone));
            return new WhatsAppSendResult(false, null, $"HTTP error: {ex.Message}");
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            _logger.Error(ex, "Timeout sending WhatsApp message to {Recipient}", MaskPhone(recipientPhone));
            return new WhatsAppSendResult(false, null, "Request timed out");
        }
    }

    /// <summary>
    /// Sends a 2FA verification code via WhatsApp text message.
    /// </summary>
    public async Task<WhatsAppSendResult> Send2FACodeAsync(
        string recipientPhone,
        string code,
        CancellationToken ct = default)
    {
        var url = $"{BaseUrl}/{_phoneNumberId}/messages";

        var payload = new
        {
            messaging_product = "whatsapp",
            to = recipientPhone,
            type = "text",
            text = new
            {
                body = $"Your Nahar Developers DMS verification code is: {code}. Valid for 5 minutes. Do not share this code."
            }
        };

        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _accessToken);

        try
        {
            var response = await _httpClient.SendAsync(request, ct);
            var responseBody = await response.Content.ReadAsStringAsync(ct);

            if (response.IsSuccessStatusCode)
            {
                var result = JsonSerializer.Deserialize<WhatsAppApiResponse>(responseBody);
                var messageId = result?.Messages?.FirstOrDefault()?.Id;

                _logger.Information("WhatsApp 2FA code sent to {Recipient}", MaskPhone(recipientPhone));
                return new WhatsAppSendResult(true, messageId, null);
            }

            _logger.Warning(
                "WhatsApp 2FA delivery failed for {Recipient}: {StatusCode}",
                MaskPhone(recipientPhone), (int)response.StatusCode);

            return new WhatsAppSendResult(false, null, $"API returned {(int)response.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.Error(ex, "Failed to send WhatsApp 2FA code to {Recipient}", MaskPhone(recipientPhone));
            return new WhatsAppSendResult(false, null, ex.Message);
        }
    }

    private static string MaskPhone(string phone)
    {
        if (phone.Length <= 4)
            return "****";
        return string.Concat("****", phone.AsSpan(phone.Length - 4));
    }
}

/// <summary>
/// Result of a WhatsApp send operation.
/// </summary>
public sealed record WhatsAppSendResult(bool IsSuccess, string? MessageId, string? ErrorMessage);

/// <summary>
/// Deserialization model for the WhatsApp Cloud API response.
/// </summary>
internal sealed class WhatsAppApiResponse
{
    [JsonPropertyName("messages")]
    public List<WhatsAppMessageEntry>? Messages { get; set; }
}

internal sealed class WhatsAppMessageEntry
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }
}
