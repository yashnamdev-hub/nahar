using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles notification delivery history and WhatsApp webhook processing.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly INotificationAppService _notificationService;
    private readonly ILogger<NotificationsController> _logger;

    public NotificationsController(INotificationAppService notificationService, ILogger<NotificationsController> logger)
    {
        _notificationService = notificationService;
        _logger = logger;
    }

    /// <summary>
    /// Get notification delivery history for the authenticated user.
    /// Returns paginated list of notifications across all channels (WhatsApp, email, in-app).
    /// </summary>
    [HttpGet("history")]
    [ProducesResponseType(typeof(NotificationHistoryResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetHistory(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var userId = ExtractUserId();

        // Clamp pagination values
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var result = await _notificationService.GetNotificationHistoryAsync(
            userId, new PaginationParams(page, pageSize), ct);

        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/query-failed",
                title: "Query Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var pagedResult = result.Value;

        var response = new NotificationHistoryResponseDto
        {
            TotalCount = pagedResult.TotalCount,
            Page = pagedResult.Page,
            PageSize = pagedResult.PageSize,
            TotalPages = pagedResult.TotalPages,
            Items = pagedResult.Items.Select(n => new NotificationItemDto
            {
                Id = n.Id,
                Channel = n.Channel,
                TemplateName = n.TemplateName,
                MessageContent = n.MessageContent,
                DeliveryStatus = n.DeliveryStatus,
                RetryCount = n.RetryCount,
                ExternalMessageId = n.ExternalMessageId,
                CreatedAt = n.CreatedAt,
                DeliveredAt = n.DeliveredAt
            }).ToList()
        };

        return Ok(response);
    }

    /// <summary>
    /// Meta WhatsApp Cloud API Webhook handshake verification endpoint.
    /// Returns hub.challenge when hub.verify_token matches configured value.
    /// </summary>
    [HttpGet("webhook")]
    [AllowAnonymous]
    public IActionResult VerifyWhatsAppWebhook(
        [FromQuery(Name = "hub.mode")] string? mode,
        [FromQuery(Name = "hub.verify_token")] string? verifyToken,
        [FromQuery(Name = "hub.challenge")] string? challenge,
        [FromServices] Microsoft.Extensions.Configuration.IConfiguration configuration)
    {
        var expectedToken = configuration["WhatsApp:WebhookVerifyToken"] ?? "mcl_dms_whatsapp_webhook_2026";
        if (mode == "subscribe" && verifyToken == expectedToken)
        {
            _logger.LogInformation("Meta WhatsApp webhook challenge verified successfully!");
            return Content(challenge ?? string.Empty);
        }

        _logger.LogWarning("Meta WhatsApp webhook verification failed. Mode: {Mode}, Token: {Token}", mode, verifyToken);
        return Forbid();
    }

    /// <summary>
    /// WhatsApp webhook endpoint for incoming messages from Meta WhatsApp Cloud API.
    /// This endpoint is unauthenticated — verification is done via X-Hub-Signature-256 header.
    /// </summary>
    [HttpPost("webhook")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> WhatsAppWebhook(CancellationToken ct)
    {
        // Read raw body for signature verification
        using var reader = new StreamReader(Request.Body);
        var rawPayload = await reader.ReadToEndAsync(ct);

        if (string.IsNullOrWhiteSpace(rawPayload))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Validation Failed",
                detail: "Webhook payload is empty.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        // Extract X-Hub-Signature-256 header for verification
        var signature = Request.Headers["X-Hub-Signature-256"].FirstOrDefault();

        _logger.LogInformation("WhatsApp webhook received. Payload size: {Size} bytes", rawPayload.Length);

        var result = await _notificationService.ProcessWhatsAppWebhookAsync(rawPayload, signature, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("WhatsApp webhook processing failed: {Error}", result.Error);

            if (result.Error!.Contains("signature", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/webhook-signature-invalid",
                    title: "Webhook Signature Invalid",
                    detail: result.Error,
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/webhook-processing-failed",
                title: "Webhook Processing Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        // Meta expects a 200 OK response to acknowledge webhook receipt
        return Ok(new { status = "received" });
    }

    // ─── Helper Methods ───────────────────────────────────────────────────────────

    /// <summary>
    /// Extracts the authenticated user's ID from the JWT token.
    /// </summary>
    private int ExtractUserId()
    {
        var userIdClaim = User.FindFirst("sub")?.Value;
        if (!int.TryParse(userIdClaim, out var userId))
        {
            throw new UnauthorizedAccessException("User identity could not be resolved from token.");
        }

        return userId;
    }
}

// ─── Request/Response DTOs ──────────────────────────────────────────────────────

/// <summary>
/// Response DTO for notification history listing.
/// </summary>
public sealed record NotificationHistoryResponseDto
{
    /// <summary>Total number of notifications.</summary>
    public long TotalCount { get; init; }

    /// <summary>Current page number.</summary>
    public int Page { get; init; }

    /// <summary>Page size.</summary>
    public int PageSize { get; init; }

    /// <summary>Total number of pages.</summary>
    public int TotalPages { get; init; }

    /// <summary>Notification items.</summary>
    public IReadOnlyList<NotificationItemDto> Items { get; init; } = Array.Empty<NotificationItemDto>();
}

/// <summary>
/// Individual notification record.
/// </summary>
public sealed record NotificationItemDto
{
    /// <summary>Notification ID.</summary>
    public int Id { get; init; }

    /// <summary>Delivery channel (whatsapp, email, in_app).</summary>
    public string Channel { get; init; } = string.Empty;

    /// <summary>Template name used for the notification.</summary>
    public string TemplateName { get; init; } = string.Empty;

    /// <summary>Message content.</summary>
    public string MessageContent { get; init; } = string.Empty;

    /// <summary>Delivery status (queued, sent, delivered, failed).</summary>
    public string DeliveryStatus { get; init; } = string.Empty;

    /// <summary>Number of retry attempts.</summary>
    public int RetryCount { get; init; }

    /// <summary>External message ID from the delivery provider.</summary>
    public string? ExternalMessageId { get; init; }

    /// <summary>Notification creation timestamp.</summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>Delivery timestamp (null if not yet delivered).</summary>
    public DateTime? DeliveredAt { get; init; }
}
