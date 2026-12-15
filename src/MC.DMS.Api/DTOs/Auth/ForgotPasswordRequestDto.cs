using System.ComponentModel.DataAnnotations;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Request DTO for initiating forgot password flow.
/// </summary>
public sealed record ForgotPasswordRequestDto(
    [Required(ErrorMessage = "Username or email is required.")]
    string UsernameOrEmail);
