using System.ComponentModel.DataAnnotations;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Request DTO for the change password endpoint.
/// </summary>
public sealed record ChangePasswordRequestDto(
    [Required] string CurrentPassword,
    [Required]
    [MinLength(8, ErrorMessage = "Password must be at least 8 characters.")]
    string NewPassword,
    [Required] string ConfirmNewPassword);
