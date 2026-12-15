using System.ComponentModel.DataAnnotations;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Request DTO for the logout endpoint.
/// </summary>
public sealed record LogoutRequestDto(
    [Required] string RefreshToken,
    int? LoginHistoryId);
