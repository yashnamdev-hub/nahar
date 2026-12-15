using System.Text;
using System.Text.RegularExpressions;

namespace MC.DMS.SharedKernel.Extensions;

/// <summary>
/// Common string helper extension methods.
/// </summary>
public static partial class StringExtensions
{
    /// <summary>
    /// Truncates the string to the specified maximum length, appending an ellipsis if truncated.
    /// </summary>
    public static string Truncate(this string? value, int maxLength, string suffix = "...")
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        if (maxLength <= 0)
            return string.Empty;

        if (value.Length <= maxLength)
            return value;

        int truncateAt = maxLength - suffix.Length;
        if (truncateAt <= 0)
            return value[..maxLength];

        return string.Concat(value.AsSpan(0, truncateAt), suffix);
    }

    /// <summary>
    /// Converts a string to a URL-friendly slug (lowercase, hyphens, no special characters).
    /// </summary>
    public static string ToSlug(this string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        // Convert to lowercase
        var slug = value.ToLowerInvariant();

        // Replace spaces and underscores with hyphens
        slug = slug.Replace(' ', '-').Replace('_', '-');

        // Remove non-alphanumeric characters (keep hyphens)
        slug = NonAlphanumericRegex().Replace(slug, string.Empty);

        // Collapse multiple hyphens into one
        slug = MultipleHyphensRegex().Replace(slug, "-");

        // Trim leading/trailing hyphens
        return slug.Trim('-');
    }

    /// <summary>
    /// Returns true if the string is null, empty, or consists only of whitespace.
    /// </summary>
    public static bool IsNullOrWhiteSpace(this string? value) =>
        string.IsNullOrWhiteSpace(value);

    [GeneratedRegex("[^a-z0-9-]")]
    private static partial Regex NonAlphanumericRegex();

    [GeneratedRegex("-{2,}")]
    private static partial Regex MultipleHyphensRegex();
}
