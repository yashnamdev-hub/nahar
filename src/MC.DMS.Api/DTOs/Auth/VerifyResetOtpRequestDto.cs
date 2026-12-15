using System.ComponentModel.DataAnnotations;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Request DTO for verifying password reset OTP.
/// </summary>
public sealed record VerifyResetOtpRequestDto(
    [Required] Guid SessionId,
    [Required]
    [StringLength(6, MinimumLength = 6, ErrorMessage = "Code must be exactly 6 digits.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Code must be exactly 6 numeric digits.")]
    string Code);
