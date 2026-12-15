using System.ComponentModel.DataAnnotations;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Request DTO for the login endpoint.
/// </summary>
public sealed record LoginRequestDto(
    [Required] string Username,
    [Required] string Password);
