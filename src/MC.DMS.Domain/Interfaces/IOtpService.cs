namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Contract for OTP generation and verification.
/// </summary>
public interface IOtpService
{
    /// <summary>
    /// Verifies the provided OTP code for a given user.
    /// </summary>
    Task<bool> VerifyAsync(int userId, string otpCode, CancellationToken ct = default);
}
