using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MC.DMS.Domain.Entities;
using MC.DMS.Domain.Interfaces;
using MC.DMS.Domain.ValueObjects;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements notification history and WhatsApp webhook processing operations.
/// Supports automated inbound document retrieval queries from citizens & officers.
/// </summary>
public sealed class NotificationAppService : INotificationAppService
{
    private readonly INotificationLogRepository _notificationLogRepository;
    private readonly IWhatsAppWebhookSettings _settings;
    private readonly IDocumentRepository? _documentRepository;
    private readonly IShareLinkRepository? _shareLinkRepository;
    private readonly INotificationService? _notificationService;

    public NotificationAppService(
        INotificationLogRepository notificationLogRepository,
        IWhatsAppWebhookSettings settings,
        IDocumentRepository? documentRepository = null,
        IShareLinkRepository? shareLinkRepository = null,
        INotificationService? notificationService = null)
    {
        _notificationLogRepository = notificationLogRepository;
        _settings = settings;
        _documentRepository = documentRepository;
        _shareLinkRepository = shareLinkRepository;
        _notificationService = notificationService;
    }

    public async Task<Result<PagedResult<NotificationLogRecord>>> GetNotificationHistoryAsync(
        int userId, PaginationParams pagination, CancellationToken ct = default)
    {
        var result = await _notificationLogRepository.GetByUserAsync(userId, pagination, ct);
        return Result<PagedResult<NotificationLogRecord>>.Success(result);
    }

    public async Task<Result> ProcessWhatsAppWebhookAsync(
        string rawPayload, string? signature, CancellationToken ct = default)
    {
        var appSecret = _settings.AppSecret;
        if (!string.IsNullOrEmpty(appSecret) && !string.IsNullOrEmpty(signature))
        {
            var isValid = VerifySignature(rawPayload, signature, appSecret);
            if (!isValid)
            {
                return Result.Failure("Webhook signature verification failed.");
            }
        }
        else if (!string.IsNullOrEmpty(appSecret) && string.IsNullOrEmpty(signature))
        {
            return Result.Failure("Webhook signature verification failed. Missing X-Hub-Signature-256 header.");
        }

        // Parse inbound messages from Meta Cloud API
        try
        {
            using var doc = JsonDocument.Parse(rawPayload);
            if (doc.RootElement.TryGetProperty("entry", out var entries))
            {
                foreach (var entry in entries.EnumerateArray())
                {
                    if (entry.TryGetProperty("changes", out var changes))
                    {
                        foreach (var change in changes.EnumerateArray())
                        {
                            if (change.TryGetProperty("value", out var val) && val.TryGetProperty("messages", out var msgs))
                            {
                                foreach (var msg in msgs.EnumerateArray())
                                {
                                    var from = msg.TryGetProperty("from", out var f) ? f.GetString() : null;
                                    var text = msg.TryGetProperty("text", out var t) && t.TryGetProperty("body", out var b) ? b.GetString() : null;
                                    if (!string.IsNullOrEmpty(from) && !string.IsNullOrEmpty(text))
                                    {
                                        await HandleIncomingWhatsAppQueryAsync(from, text, ct);
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        catch
        {
            // Swallowed so webhook acknowledgement (200 OK) is not blocked
        }

        return Result.Success();
    }

    private async Task HandleIncomingWhatsAppQueryAsync(string fromPhone, string queryText, CancellationToken ct)
    {
        if (_documentRepository == null || _shareLinkRepository == null || _notificationService == null)
            return;

        var cleanText = queryText.Trim();
        var match = Regex.Match(cleanText, @"(?:deed|doc|file|get|view)?\s*[:#\-\s]?\s*([A-Za-z0-9\-\/]+)", RegexOptions.IgnoreCase);
        var targetDocRef = match.Success && match.Groups[1].Value.Length >= 2 ? match.Groups[1].Value : cleanText;

        DocumentRecord? doc = null;
        if (int.TryParse(targetDocRef, out var docId))
        {
            doc = await _documentRepository.GetByIdAsync(docId, ct);
        }

        if (doc == null)
        {
            var paged = await _documentRepository.GetPagedAsync(
                new DocumentFilterParams { SearchText = targetDocRef },
                new PaginationParams(1, 1),
                ct: ct);

            var firstItem = paged.Items.FirstOrDefault();
            if (firstItem != null)
            {
                doc = await _documentRepository.GetByIdAsync(firstItem.Id, ct);
            }
        }

        if (doc != null && !doc.IsDeleted)
        {
            // Generate a 24-hour View-Only link for WhatsApp requester (No download, No print)
            var shareLink = ShareLink.Create(
                documentId: new DocumentId(doc.Id),
                sharedBy: new UserId(1), // System
                expiresAt: DateTime.UtcNow.AddDays(1),
                isRedacted: false,
                redactedStorageKey: null,
                passcodeHash: null,
                maxViews: 25,
                targetAudienceType: "EXTERNAL_PARTY",
                allowedUserIds: null,
                allowedRoleIds: null,
                recipientPhone: fromPhone,
                recipientEmail: null,
                requireAuth: false,
                requireOtp: false,
                allowDownload: false,
                allowPrint: false);

            await _shareLinkRepository.CreateAsync(shareLink, ct);

            var replyMessage = $"🏢 *Nahar Developers — DMS*\n━━━━━━━━━━━━━━━━━━━━\n📄 *Document Found:* {doc.Filename}\n📑 *Ref:* {doc.FileNumber ?? $"DOC-{doc.Id}"}\n\n👉 Click below to view the document (View-Only, valid for 24 hours):\nhttps://mcdms.atishay.com/shared/{shareLink.AccessToken}\n\n_Note: Download and print are disabled for compliance & data protection._";

            await _notificationService.SendDirectAsync(fromPhone, replyMessage, ct);
        }
        else
        {
            var notFoundReply = $"🏢 *Nahar Developers DMS*\n━━━━━━━━━━━━━━━━━━━━\n❌ No document found matching '{cleanText}'.\n\nPlease check the Deed / File number and try again, or visit https://mcdms.atishay.com.";
            await _notificationService.SendDirectAsync(fromPhone, notFoundReply, ct);
        }
    }

    private static bool VerifySignature(string payload, string signature, string appSecret)
    {
        if (!signature.StartsWith("sha256="))
            return false;

        var expectedHash = signature["sha256=".Length..];
        var keyBytes = Encoding.UTF8.GetBytes(appSecret);
        var payloadBytes = Encoding.UTF8.GetBytes(payload);

        using var hmac = new HMACSHA256(keyBytes);
        var computedHash = hmac.ComputeHash(payloadBytes);
        var computedHashHex = Convert.ToHexString(computedHash).ToLowerInvariant();

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(computedHashHex),
            Encoding.UTF8.GetBytes(expectedHash));
    }
}
