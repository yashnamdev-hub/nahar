using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for all authentication operations:
/// login, 2FA verification, token refresh, logout, and password management.
/// </summary>
public interface IAuthService
{
    /// <summary>Validates credentials and initiates the 2FA flow.</summary>
    Task<Result<LoginResponse>> LoginAsync(string username, string password, string? ipAddress, CancellationToken ct = default);

    /// <summary>Resends a new 2FA code for an active 2FA session.</summary>
    Task<Result<LoginResponse>> Resend2FAAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>Verifies the 6-digit 2FA code and issues JWT tokens on success.</summary>
    Task<Result<AuthTokenResponse>> Verify2FAAsync(Guid sessionId, string code, string? ipAddress, CancellationToken ct = default);

    /// <summary>Rotates the refresh token and issues a new JWT token pair.</summary>
    Task<Result<AuthTokenResponse>> RefreshTokenAsync(string refreshToken, CancellationToken ct = default);

    /// <summary>Revokes the refresh token and records logout in login_history.</summary>
    Task<Result> LogoutAsync(int userId, string refreshToken, int? loginHistoryId, CancellationToken ct = default);

    /// <summary>Validates old password and updates the hash/salt with a 90-day expiry.</summary>
    Task<Result> ChangePasswordAsync(int userId, string currentPassword, string newPassword, CancellationToken ct = default);

    /// <summary>Initiates forgot password flow by generating an OTP and sending via Email/WhatsApp.</summary>
    Task<Result<ForgotPasswordResponse>> ForgotPasswordAsync(string usernameOrEmail, CancellationToken ct = default);

    /// <summary>Verifies 6-digit password reset OTP code and returns a single-use reset token.</summary>
    Task<Result<VerifyResetOtpResponse>> VerifyResetOtpAsync(Guid sessionId, string code, CancellationToken ct = default);

    /// <summary>Resets the user password using a verified reset session and reset token.</summary>
    Task<Result> ResetPasswordAsync(Guid sessionId, string resetToken, string newPassword, string confirmPassword, CancellationToken ct = default);
}

/// <summary>
/// Response returned after successful 2FA verification.
/// </summary>
public sealed record AuthTokenResponse(
    string AccessToken,
    string RefreshToken,
    DateTime ExpiresAt,
    int UserId,
    string FullName,
    string Role,
    string? SessionId = null);

/// <summary>
/// Response returned after initiating forgot password.
/// </summary>
public sealed record ForgotPasswordResponse(
    Guid SessionId,
    string MaskedContact,
    string Channel);

/// <summary>
/// Response returned after verifying password reset OTP.
/// </summary>
public sealed record VerifyResetOtpResponse(
    Guid SessionId,
    string ResetToken);
