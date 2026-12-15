using System.ComponentModel.DataAnnotations;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Request DTO for setting a new password using a verified reset token.
/// </summary>
public sealed class ResetPasswordRequestDto
{
    [Required]
    public Guid SessionId { get; init; }

    [Required]
    public string ResetToken { get; init; } = string.Empty;

    [Required]
    [MinLength(8, ErrorMessage = "Password must be at least 8 characters long.")]
    public string NewPassword { get; init; } = string.Empty;

    [Required]
    [Compare(nameof(NewPassword), ErrorMessage = "New password and confirmation password do not match.")]
    public string ConfirmPassword { get; init; } = string.Empty;
}
