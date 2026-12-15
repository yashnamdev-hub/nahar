namespace MC.DMS.SharedKernel.Constants;

/// <summary>
/// Centralized validation limits and patterns matching the agreed frontend and backend rules.
/// </summary>
public static class ValidationConstants
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 30;

    public const int FullNameMinLength = 2;
    public const int FullNameMaxLength = 50;

    public const int EmailMaxLength = 30;

    public const int PhoneLength = 10;
    public const int PhoneMaxLength = 10;

    public const int WhatsappLength = 10;
    public const int WhatsappMaxLength = 10;

    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 50;

    public const int SearchMaxLength = 100;
    public const int StandardNameMaxLength = 50;
    public const int DescriptionMaxLength = 500;

    public const string EmailRegexPattern = @"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$";
    public const string UsernameRegexPattern = @"^[a-zA-Z0-9._-]+$";
    public const string PhoneRegexPattern = @"^[6-9]\d{9}$";
}
