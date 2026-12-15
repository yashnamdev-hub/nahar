namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Response DTO returned after successful credential validation, indicating 2FA is required.
/// </summary>
public sealed record LoginResponseDto(
    Guid SessionId,
    string MaskedContact,
    string Channel);
