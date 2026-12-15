namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Response DTO returned after initiating forgot password.
/// </summary>
public sealed record ForgotPasswordResponseDto(
    Guid SessionId,
    string MaskedContact,
    string Channel);
