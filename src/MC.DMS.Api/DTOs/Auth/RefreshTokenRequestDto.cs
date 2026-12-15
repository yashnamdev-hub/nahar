using System.ComponentModel.DataAnnotations;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Request DTO for the token refresh endpoint.
/// </summary>
public sealed record RefreshTokenRequestDto(
    [Required] string RefreshToken);
