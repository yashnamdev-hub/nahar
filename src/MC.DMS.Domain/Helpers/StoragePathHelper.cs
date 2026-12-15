using System.Text.RegularExpressions;

namespace MC.DMS.Domain.Helpers;

/// <summary>
/// Centralizes folder hierarchy naming and path normalization for Zone/Block/Date storage segregation.
/// </summary>
public static partial class StoragePathHelper
{
    private static readonly TimeSpan IstOffset = TimeSpan.FromHours(5.5);

    [GeneratedRegex(@"\bward\b", RegexOptions.IgnoreCase)]
    private static partial Regex WardWordRegex();

    /// <summary>
    /// Returns the current date/time in Indian Standard Time (UTC+05:30).
    /// </summary>
    public static DateTime GetCurrentIstTime() =>
        DateTimeOffset.UtcNow.ToOffset(IstOffset).DateTime;

    /// <summary>
    /// Converts a DateTimeOffset to Indian Standard Time (UTC+05:30).
    /// </summary>
    public static DateTime ToIstDateTime(DateTimeOffset timestamp) =>
        timestamp.ToOffset(IstOffset).DateTime;

    /// <summary>
    /// Converts a DateTime to Indian Standard Time (UTC+05:30).
    /// Unspecified DateTimes are treated as UTC to match database UTC storage.
    /// </summary>
    public static DateTime ToIstDateTime(DateTime timestamp)
    {
        var utc = timestamp.Kind switch
        {
            DateTimeKind.Utc => timestamp,
            DateTimeKind.Local => timestamp.ToUniversalTime(),
            _ => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)
        };
        return new DateTimeOffset(utc, TimeSpan.Zero).ToOffset(IstOffset).DateTime;
    }

    /// <summary>
    /// Normalizes legacy "Ward" display text to "Block" (e.g., "Ward 5" -> "Block 5").
    /// </summary>
    public static string? NormalizeBlockDisplay(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        return WardWordRegex().Replace(value, m => char.IsUpper(m.Value[0]) ? "Block" : "block");
    }

    /// <summary>
    /// Formats a date into the standardized DD__MM__YYYY folder name.
    /// </summary>
    public static string FormatDateFolder(DateTime uploadDate) =>
        uploadDate.ToString("dd__MM__yyyy");

    /// <summary>
    /// Sanitizes a Zone or Block name for safe, consistent filesystem directory names.
    /// Prevents path traversal and strips invalid filesystem characters.
    /// </summary>
    public static string SanitizeFolderName(string? name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name))
            return fallback;

        var sanitized = name.Trim()
            .Replace(' ', '_')
            .Replace('/', '_')
            .Replace('\\', '_');

        foreach (var c in Path.GetInvalidFileNameChars())
        {
            sanitized = sanitized.Replace(c, '_');
        }

        while (sanitized.Contains("__", StringComparison.Ordinal))
        {
            sanitized = sanitized.Replace("__", "_", StringComparison.Ordinal);
        }

        sanitized = sanitized.Trim('_', '.');

        if (string.IsNullOrWhiteSpace(sanitized))
            return fallback;

        if (sanitized.Length > 80)
            sanitized = sanitized[..80].TrimEnd('_', '.');

        return string.IsNullOrWhiteSpace(sanitized) ? fallback : sanitized;
    }

    /// <summary>
    /// Builds the relative folder path: {Zone}/{Block}/{dd__MM__yyyy}.
    /// </summary>
    public static string BuildRelativeFolderPath(string? zoneName, string? blockName, DateTime uploadDate)
    {
        var zone = SanitizeFolderName(zoneName, "Unzoned");
        var block = SanitizeFolderName(NormalizeBlockDisplay(blockName), "Unblocked");
        var dateFolder = FormatDateFolder(uploadDate);
        return $"{zone}/{block}/{dateFolder}";
    }

    /// <summary>
    /// Builds the full storage key: {Zone}/{Block}/{dd__MM__yyyy}/{storedFileName}.
    /// </summary>
    public static string BuildStorageKey(string? zoneName, string? blockName, DateTime uploadDate, string storedFileName)
    {
        var safeFileName = Path.GetFileName(storedFileName.Replace('\\', '/'));
        var folder = BuildRelativeFolderPath(zoneName, blockName, uploadDate);
        return $"{folder}/{safeFileName}";
    }

    /// <summary>
    /// Normalizes directory separators to forward slashes and strips any leading Uploads/ prefix.
    /// </summary>
    public static string NormalizeStorageKey(string? storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return string.Empty;

        var normalized = storageKey.Trim().Replace('\\', '/').TrimStart('/');
        if (normalized.StartsWith("Uploads/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[8..].TrimStart('/');
        }
        return normalized;
    }
}
