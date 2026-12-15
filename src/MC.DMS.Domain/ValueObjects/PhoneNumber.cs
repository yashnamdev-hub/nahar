using System.Text.RegularExpressions;

namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Value object representing a validated Indian phone number.
/// Accepts format: +91XXXXXXXXXX (10 digits after country code).
/// </summary>
public readonly record struct PhoneNumber
{
    private static readonly Regex IndianPhonePattern = new(
        @"^\+91[6-9]\d{9}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public string Value { get; }

    public PhoneNumber(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Phone number cannot be empty.", nameof(value));

        var normalized = value.Replace(" ", "").Replace("-", "");

        if (!IndianPhonePattern.IsMatch(normalized))
            throw new ArgumentException(
                $"'{value}' is not a valid Indian phone number. Expected format: +91XXXXXXXXXX (10 digits after +91, starting with 6-9).",
                nameof(value));

        Value = normalized;
    }

    public static implicit operator string(PhoneNumber phone) => phone.Value;
    public static explicit operator PhoneNumber(string value) => new(value);

    public override string ToString() => Value;
}
