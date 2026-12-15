using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a shareable link for document access with optional redaction and passcode.
/// </summary>
public class ShareLink
{
    public int Id { get; private set; }
    public DocumentId DocumentId { get; private set; }
    public UserId SharedBy { get; private set; }
    public string AccessToken { get; private set; } = default!;
    public string? PasscodeHash { get; private set; }
    public bool IsRedacted { get; private set; }
    public StorageKey? RedactedStorageKey { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public int? MaxViews { get; private set; }
    public int CurrentViews { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // Controlled Sharing & Audience Controls
    public string TargetAudienceType { get; private set; } = "ANYONE_WITH_PASSCODE";
    public string? AllowedUserIds { get; private set; }
    public string? AllowedRoleIds { get; private set; }
    public string? RecipientPhone { get; private set; }
    public string? RecipientEmail { get; private set; }
    public bool RequireAuth { get; private set; } = true;
    public bool RequireOtp { get; private set; } = false;
    public bool AllowDownload { get; private set; } = false;
    public bool AllowPrint { get; private set; } = false;

    private ShareLink() { }

    /// <summary>
    /// Creates a new ShareLink with domain validation.
    /// </summary>
    public static ShareLink Create(
        DocumentId documentId,
        UserId sharedBy,
        DateTime expiresAt,
        bool isRedacted = false,
        StorageKey? redactedStorageKey = null,
        string? passcodeHash = null,
        int? maxViews = null,
        string targetAudienceType = "ANYONE_WITH_PASSCODE",
        string? allowedUserIds = null,
        string? allowedRoleIds = null,
        string? recipientPhone = null,
        string? recipientEmail = null,
        bool requireAuth = true,
        bool requireOtp = false,
        bool allowDownload = false,
        bool allowPrint = false)
    {
        if (expiresAt <= DateTime.UtcNow)
            throw new ArgumentException("Expiration date must be in the future.", nameof(expiresAt));

        if (maxViews.HasValue && maxViews.Value <= 0)
            throw new ArgumentException("Max views must be a positive number.", nameof(maxViews));

        if (isRedacted && redactedStorageKey is null)
            throw new ArgumentException("Redacted storage key is required when redaction is enabled.", nameof(redactedStorageKey));

        return new ShareLink
        {
            Id = 0,
            DocumentId = documentId,
            SharedBy = sharedBy,
            AccessToken = GenerateAccessToken(),
            PasscodeHash = passcodeHash,
            IsRedacted = isRedacted,
            RedactedStorageKey = redactedStorageKey,
            ExpiresAt = expiresAt,
            MaxViews = maxViews,
            CurrentViews = 0,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            TargetAudienceType = targetAudienceType,
            AllowedUserIds = allowedUserIds,
            AllowedRoleIds = allowedRoleIds,
            RecipientPhone = recipientPhone,
            RecipientEmail = recipientEmail,
            RequireAuth = requireAuth,
            RequireOtp = requireOtp,
            AllowDownload = allowDownload,
            AllowPrint = allowPrint
        };
    }

    /// <summary>
    /// Reconstitutes a ShareLink from persistence.
    /// </summary>
    public static ShareLink Reconstitute(
        int id, DocumentId documentId, UserId sharedBy, string accessToken,
        string? passcodeHash, bool isRedacted, StorageKey? redactedStorageKey,
        DateTime expiresAt, int? maxViews, int currentViews, bool isActive, DateTime createdAt,
        string targetAudienceType = "ANYONE_WITH_PASSCODE",
        string? allowedUserIds = null,
        string? allowedRoleIds = null,
        string? recipientPhone = null,
        string? recipientEmail = null,
        bool requireAuth = true,
        bool requireOtp = false,
        bool allowDownload = false,
        bool allowPrint = false)
    {
        return new ShareLink
        {
            Id = id,
            DocumentId = documentId,
            SharedBy = sharedBy,
            AccessToken = accessToken,
            PasscodeHash = passcodeHash,
            IsRedacted = isRedacted,
            RedactedStorageKey = redactedStorageKey,
            ExpiresAt = expiresAt,
            MaxViews = maxViews,
            CurrentViews = currentViews,
            IsActive = isActive,
            CreatedAt = createdAt,
            TargetAudienceType = targetAudienceType,
            AllowedUserIds = allowedUserIds,
            AllowedRoleIds = allowedRoleIds,
            RecipientPhone = recipientPhone,
            RecipientEmail = recipientEmail,
            RequireAuth = requireAuth,
            RequireOtp = requireOtp,
            AllowDownload = allowDownload,
            AllowPrint = allowPrint
        };
    }

    /// <summary>
    /// Returns true if the share link has expired or exceeded max views.
    /// </summary>
    public bool IsExpired =>
        !IsActive ||
        DateTime.UtcNow > ExpiresAt ||
        (MaxViews.HasValue && CurrentViews >= MaxViews.Value);

    /// <summary>
    /// Increments the view counter. Throws if link has expired.
    /// </summary>
    public void RecordView()
    {
        if (IsExpired)
            throw new InvalidOperationException("Cannot record a view on an expired share link.");

        CurrentViews++;
    }

    /// <summary>
    /// Deactivates the share link.
    /// </summary>
    public void Deactivate()
    {
        IsActive = false;
    }

    private static string GenerateAccessToken()
    {
        return Convert.ToBase64String(Guid.NewGuid().ToByteArray())
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }
}
