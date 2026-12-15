using System.ComponentModel.DataAnnotations;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Request DTO for resending 2FA code.
/// </summary>
public sealed record Resend2FARequestDto(
    [Required] Guid SessionId);
