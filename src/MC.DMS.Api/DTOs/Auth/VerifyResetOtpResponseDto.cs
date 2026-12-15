namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Response DTO returned after verifying password reset OTP.
/// </summary>
public sealed record VerifyResetOtpResponseDto(
    Guid SessionId,
    string ResetToken);
