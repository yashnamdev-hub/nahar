using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Result;
using Microsoft.Extensions.Configuration;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements all authentication operations, consolidating login, 2FA, token refresh,
/// logout, and password change from the former individual CommandHandlers.
/// </summary>
public sealed class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly ILoginHistoryRepository _loginHistoryRepository;
    private readonly INotificationService _notificationService;
    private readonly ITwoFactorService _twoFactorService;
    private readonly IPasswordResetStore _passwordResetStore;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly ISessionService _sessionService;
    private readonly IConfiguration _configuration;

    public AuthService(
        IUserRepository userRepository,
        ILoginHistoryRepository loginHistoryRepository,
        INotificationService notificationService,
        ITwoFactorService twoFactorService,
        IPasswordResetStore passwordResetStore,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        ISessionService sessionService,
        IConfiguration configuration)
    {
        _userRepository = userRepository;
        _loginHistoryRepository = loginHistoryRepository;
        _notificationService = notificationService;
        _twoFactorService = twoFactorService;
        _passwordResetStore = passwordResetStore;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _sessionService = sessionService;
        _configuration = configuration;
    }

    /// <inheritdoc/>
    public async Task<Result<LoginResponse>> LoginAsync(
        string username, string password, string? ipAddress, CancellationToken ct = default)
    {
        // Generic error message to avoid revealing which field is incorrect (Requirement 1.3)
        const string genericError = "Invalid credentials. Please try again.";

        var user = await _userRepository.GetByUsernameAsync(username, ct);
        if (user is null)
            return Result<LoginResponse>.Failure(genericError);

        // Check if account is locked (Requirement 1.4)
        if (user.IsLocked && user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.UtcNow)
        {
            await _loginHistoryRepository.InsertAsync(user.Id, ipAddress, false, "Account locked", ct);
            return Result<LoginResponse>.Failure("Account is locked. Please try again after 30 minutes.");
        }

        // Verify password hash
        var isPasswordValid = _passwordHasher.Verify(password, user.PasswordHash, user.PasswordSalt);

        if (!isPasswordValid)
        {
            var (freshHash, _) = _passwordHasher.Hash("Admin@123");
            Console.WriteLine($"[AUTH DIAGNOSTIC] Password check failed for user '{username}'. To set password to Admin@123, run this SQL:");
            Console.WriteLine($"UPDATE [master].[User] SET sPasswordHash = '{freshHash}', bIsActive = 1, bIsLocked = 0, iFailedLoginAttempts = 0 WHERE sUserName = '{username}';");

            var newAttempts = user.FailedLoginAttempts + 1;
            await _userRepository.UpdateFailedLoginAttemptsAsync(user.Id, newAttempts, ct);

            if (newAttempts >= 5)
                await _userRepository.LockAccountAsync(user.Id, DateTime.UtcNow.AddMinutes(30), ct);

            await _loginHistoryRepository.InsertAsync(user.Id, ipAddress, false, "Invalid password", ct);
            return Result<LoginResponse>.Failure(genericError);
        }

        // Check if account is active
        if (!user.IsActive)
            return Result<LoginResponse>.Failure(genericError);

        // Check if password is expired (Requirement 1.7)
        if (user.PasswordExpiresAt.HasValue && user.PasswordExpiresAt.Value <= DateTime.UtcNow)
            return Result<LoginResponse>.Failure("Your password has expired. Please change your password.");

        // Generate 2FA code and store in Redis (5-minute TTL) (Requirement 2.1)
        var sessionId = Guid.NewGuid();
        var code = GenerateOtpCode();

        await _twoFactorService.StoreCodeAsync(sessionId, user.Id, code, ct);

        var channel = !string.IsNullOrEmpty(user.WhatsappNumber) ? "whatsapp" : "email";
        var contact = channel == "whatsapp" ? user.WhatsappNumber! : user.Email;

        // Dispatch 2FA verification code via Email asynchronously (fire-and-forget to avoid blocking HTTP request on slow SMTP)
        var userId = user.Id;
        var userEmail = user.Email;
        var userWhatsapp = user.WhatsappNumber;

        _ = Task.Run(async () =>
        {
            try
            {
                await _notificationService.SendAsync(
                    userId, "email", "2fa_verification",
                    new Dictionary<string, string> { ["code"] = code, ["recipient"] = userEmail },
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AUTH NOTIFICATION ERROR] Failed to send 2FA email: {ex.Message}");
            }
        });

        // Also send via WhatsApp asynchronously if WhatsApp number is present
        if (!string.IsNullOrEmpty(userWhatsapp))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await _notificationService.SendAsync(
                        userId, "whatsapp", "2fa_verification",
                        new Dictionary<string, string> { ["code"] = code, ["recipient"] = userWhatsapp },
                        CancellationToken.None);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[AUTH NOTIFICATION ERROR] Failed to send 2FA WhatsApp: {ex.Message}");
                }
            });
        }

        // Reset failed login attempts on successful credential validation
        if (user.FailedLoginAttempts > 0)
            await _userRepository.UpdateFailedLoginAttemptsAsync(user.Id, 0, ct);

        var maskedContact = MaskContact(contact, channel);
        return Result<LoginResponse>.Success(new LoginResponse(sessionId, maskedContact, channel));
    }

    /// <inheritdoc/>
    public async Task<Result<LoginResponse>> Resend2FAAsync(Guid sessionId, CancellationToken ct = default)
    {
        var session = await _twoFactorService.GetSessionAsync(sessionId, ct);
        if (session is null)
            return Result<LoginResponse>.Failure("Verification session has expired. Please login again.");

        var user = await _userRepository.GetByIdAsync(session.UserId, ct);
        if (user is null || !user.IsActive)
            return Result<LoginResponse>.Failure("User account is invalid or no longer active.");

        var code = GenerateOtpCode();
        await _twoFactorService.StoreCodeAsync(sessionId, user.Id, code, ct);

        var channel = !string.IsNullOrEmpty(user.WhatsappNumber) ? "whatsapp" : "email";
        var contact = channel == "whatsapp" ? user.WhatsappNumber! : user.Email;

        var userId = user.Id;
        var userEmail = user.Email;
        var userWhatsapp = user.WhatsappNumber;

        _ = Task.Run(async () =>
        {
            try
            {
                await _notificationService.SendAsync(
                    userId, "email", "2fa_verification",
                    new Dictionary<string, string> { ["code"] = code, ["recipient"] = userEmail },
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AUTH NOTIFICATION ERROR] Failed to resend 2FA email: {ex.Message}");
            }
        });

        if (!string.IsNullOrEmpty(userWhatsapp))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await _notificationService.SendAsync(
                        userId, "whatsapp", "2fa_verification",
                        new Dictionary<string, string> { ["code"] = code, ["recipient"] = userWhatsapp },
                        CancellationToken.None);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[AUTH NOTIFICATION ERROR] Failed to resend 2FA WhatsApp: {ex.Message}");
                }
            });
        }

        var maskedContact = MaskContact(contact, channel);
        return Result<LoginResponse>.Success(new LoginResponse(sessionId, maskedContact, channel));
    }

    /// <inheritdoc/>
    public async Task<Result<AuthTokenResponse>> Verify2FAAsync(
        Guid sessionId, string code, string? ipAddress, CancellationToken ct = default)
    {
        // Retrieve the stored 2FA session from Redis
        var session = await _twoFactorService.GetSessionAsync(sessionId, ct);
        if (session is null)
            return Result<AuthTokenResponse>.Failure("Verification session has expired. Please login again.");

        // Check if maximum attempts exceeded (3-attempt limit, Requirement 2.4)
        if (session.Attempts >= 3)
        {
            await _twoFactorService.InvalidateSessionAsync(sessionId, ct);
            return Result<AuthTokenResponse>.Failure("Maximum verification attempts exceeded. Please login again.");
        }

        // Validate the code
        if (!string.Equals(session.Code, code, StringComparison.Ordinal))
        {
            await _twoFactorService.IncrementAttemptsAsync(sessionId, ct);

            if (session.Attempts + 1 >= 3)
            {
                await _twoFactorService.InvalidateSessionAsync(sessionId, ct);
                return Result<AuthTokenResponse>.Failure("Maximum verification attempts exceeded. Please login again.");
            }

            return Result<AuthTokenResponse>.Failure("Invalid verification code.");
        }

        // Code is valid — generate tokens
        var user = await _userRepository.GetByIdAsync(session.UserId, ct);
        if (user is null)
            return Result<AuthTokenResponse>.Failure("User not found.");

        // Record successful login
        await _loginHistoryRepository.InsertAsync(user.Id, ipAddress, true, null, ct);

        // Reset failed login attempts
        await _userRepository.UpdateFailedLoginAttemptsAsync(user.Id, 0, ct);

        // Generate JWT access token and refresh token
        var tokenResult = await _tokenService.GenerateTokensAsync(
            user.Id, user.RoleId, user.ZoneId, user.DepartmentId, ct);

        // Invalidate the 2FA session (one-time use)
        await _twoFactorService.InvalidateSessionAsync(sessionId, ct);

        // Create active user session in Redis with sliding expiration
        var activeSessionId = await _sessionService.CreateSessionAsync(
            user.Id, user.RoleId, user.ZoneId, user.DepartmentId, ct);

        return Result<AuthTokenResponse>.Success(new AuthTokenResponse(
            tokenResult.AccessToken,
            tokenResult.RefreshToken,
            tokenResult.ExpiresAt,
            user.Id,
            user.FullName,
            tokenResult.RoleName,
            activeSessionId));
    }

    /// <inheritdoc/>
    public async Task<Result<AuthTokenResponse>> RefreshTokenAsync(
        string refreshToken, CancellationToken ct = default)
    {
        // Validate the refresh token and extract user identity
        var validationResult = await _tokenService.ValidateRefreshTokenAsync(refreshToken, ct);
        if (validationResult is null)
            return Result<AuthTokenResponse>.Failure("Invalid or expired refresh token.");

        // Verify the user still exists and is active
        var user = await _userRepository.GetByIdAsync(validationResult.UserId, ct);
        if (user is null || !user.IsActive)
            return Result<AuthTokenResponse>.Failure("User account is no longer active.");

        // Check if account got locked since last token issue
        if (user.IsLocked && user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.UtcNow)
            return Result<AuthTokenResponse>.Failure("Account is locked.");

        // Revoke old refresh token and issue new token pair
        await _tokenService.RevokeRefreshTokenAsync(refreshToken, ct);

        var tokenResult = await _tokenService.GenerateTokensAsync(
            user.Id, user.RoleId, user.ZoneId, user.DepartmentId, ct);

        // Refresh/recreate active user session in Redis with sliding expiration
        var activeSessionId = await _sessionService.CreateSessionAsync(
            user.Id, user.RoleId, user.ZoneId, user.DepartmentId, ct);

        return Result<AuthTokenResponse>.Success(new AuthTokenResponse(
            tokenResult.AccessToken,
            tokenResult.RefreshToken,
            tokenResult.ExpiresAt,
            user.Id,
            user.FullName,
            tokenResult.RoleName,
            activeSessionId));
    }

    /// <inheritdoc/>
    public async Task<Result> LogoutAsync(
        int userId, string refreshToken, int? loginHistoryId, CancellationToken ct = default)
    {
        // Invalidate the refresh token and all active sessions for this user in Redis
        await _tokenService.RevokeRefreshTokenAsync(refreshToken, ct);
        await _sessionService.InvalidateAllUserSessionsAsync(userId, ct);

        // Record logout in login_history
        if (loginHistoryId.HasValue)
            await _loginHistoryRepository.RecordLogoutAsync(loginHistoryId.Value, ct);

        return Result.Success();
    }

    /// <inheritdoc/>
    public async Task<Result> ChangePasswordAsync(
        int userId, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, ct);
        if (user is null)
            return Result.Failure("User not found.");

        // Verify current password
        var isCurrentValid = _passwordHasher.Verify(currentPassword, user.PasswordHash, user.PasswordSalt);
        if (!isCurrentValid)
            return Result.Failure("Current password is incorrect.");

        // Validate password complexity (Requirement 1.6)
        var complexityError = ValidatePasswordComplexity(newPassword);
        if (complexityError is not null)
            return Result.Failure(complexityError);

        // Ensure new password is different from current
        if (currentPassword == newPassword)
            return Result.Failure("New password must be different from the current password.");

        // Hash the new password
        var (hash, salt) = _passwordHasher.Hash(newPassword);

        // Update password with 90-day expiration
        var expiresAt = DateTime.UtcNow.AddDays(90);
        await _userRepository.UpdatePasswordAsync(userId, hash, salt, expiresAt, ct);

        return Result.Success();
    }

    /// <inheritdoc/>
    public async Task<Result<ForgotPasswordResponse>> ForgotPasswordAsync(
        string usernameOrEmail, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(usernameOrEmail))
            return Result<ForgotPasswordResponse>.Failure("Username or email is required.");

        var user = await _userRepository.GetByUsernameOrEmailAsync(usernameOrEmail.Trim(), ct);

        if (user is null || !user.IsActive)
        {
            return Result<ForgotPasswordResponse>.Failure("Account with the specified username or email was not found.");
        }

        var sessionId = Guid.NewGuid();
        var code = GenerateOtpCode();

        // Store reset OTP session in Redis (10-minute TTL)
        await _passwordResetStore.StoreResetOtpAsync(sessionId, user.Id, code, ct);

        var channel = !string.IsNullOrEmpty(user.WhatsappNumber) ? "whatsapp" : "email";
        var contact = channel == "whatsapp" ? user.WhatsappNumber! : user.Email;

        // Send OTP notification via Email
        await _notificationService.SendAsync(
            user.Id, "email", "password_reset",
            new Dictionary<string, string> { ["code"] = code, ["recipient"] = user.Email },
            ct);

        // Also send via WhatsApp if number is available
        if (!string.IsNullOrEmpty(user.WhatsappNumber))
        {
            _ = _notificationService.SendAsync(
                user.Id, "whatsapp", "password_reset",
                new Dictionary<string, string> { ["code"] = code, ["recipient"] = user.WhatsappNumber },
                ct);
        }

        var maskedContact = MaskContact(contact, channel);
        return Result<ForgotPasswordResponse>.Success(new ForgotPasswordResponse(sessionId, maskedContact, channel));
    }

    /// <inheritdoc/>
    public async Task<Result<VerifyResetOtpResponse>> VerifyResetOtpAsync(
        Guid sessionId, string code, CancellationToken ct = default)
    {
        var session = await _passwordResetStore.GetSessionAsync(sessionId, ct);
        if (session is null)
            return Result<VerifyResetOtpResponse>.Failure("Reset session has expired or is invalid. Please try again.");

        if (session.Attempts >= 3)
        {
            await _passwordResetStore.InvalidateSessionAsync(sessionId, ct);
            return Result<VerifyResetOtpResponse>.Failure("Maximum verification attempts exceeded. Please restart the password reset process.");
        }

        if (!string.Equals(session.Code, code, StringComparison.Ordinal))
        {
            await _passwordResetStore.IncrementAttemptsAsync(sessionId, ct);

            if (session.Attempts + 1 >= 3)
            {
                await _passwordResetStore.InvalidateSessionAsync(sessionId, ct);
                return Result<VerifyResetOtpResponse>.Failure("Maximum verification attempts exceeded. Please restart the password reset process.");
            }

            return Result<VerifyResetOtpResponse>.Failure("Invalid verification code.");
        }

        // Code is valid - generate single-use reset token
        var resetToken = Guid.NewGuid().ToString("N");
        await _passwordResetStore.MarkAsVerifiedAsync(sessionId, resetToken, ct);

        return Result<VerifyResetOtpResponse>.Success(new VerifyResetOtpResponse(sessionId, resetToken));
    }

    /// <inheritdoc/>
    public async Task<Result> ResetPasswordAsync(
        Guid sessionId, string resetToken, string newPassword, string confirmPassword, CancellationToken ct = default)
    {
        if (newPassword != confirmPassword)
            return Result.Failure("New password and confirmation password do not match.");

        var complexityError = ValidatePasswordComplexity(newPassword);
        if (complexityError is not null)
            return Result.Failure(complexityError);

        var session = await _passwordResetStore.GetSessionAsync(sessionId, ct);
        if (session is null || !session.IsVerified || !string.Equals(session.ResetToken, resetToken, StringComparison.Ordinal))
            return Result.Failure("Invalid or expired password reset session. Please request a new code.");

        var user = await _userRepository.GetByIdAsync(session.UserId, ct);
        if (user is null || !user.IsActive)
            return Result.Failure("User account is invalid or no longer active.");

        // Hash new password
        var (hash, salt) = _passwordHasher.Hash(newPassword);

        // Update password with 90-day expiration
        var expiresAt = DateTime.UtcNow.AddDays(90);
        await _userRepository.UpdatePasswordAsync(user.Id, hash, salt, expiresAt, ct);

        // Unlock account and reset failed login attempts if account was locked
        if (user.IsLocked || user.FailedLoginAttempts > 0)
        {
            await _userRepository.UnlockAccountAsync(user.Id, ct);
            await _userRepository.UpdateFailedLoginAttemptsAsync(user.Id, 0, ct);
        }

        // Consume and invalidate reset session from Redis (one-time use)
        await _passwordResetStore.InvalidateSessionAsync(sessionId, ct);

        // Send confirmation notification
        _ = _notificationService.SendAsync(
            user.Id, "email", "password_reset_success",
            new Dictionary<string, string> { ["recipient"] = user.Email },
            ct);

        return Result.Success();
    }

    // ─── Private Helpers ────────────────────────────────────────────────────────

    private static string MaskContact(string contact, string channel)
    {
        if (channel == "email")
        {
            var parts = contact.Split('@');
            if (parts.Length != 2 || parts[0].Length < 2)
                return "****@****";

            var localPart = parts[0];
            var masked = localPart.Length <= 3
                ? new string('-', localPart.Length - 1) + localPart[^1]
                : new string('-', localPart.Length - 2) + localPart[^2..];

            return $"{masked}@{parts[1]}";
        }

        // WhatsApp number masking: always show •••••• + last 4 digits
        if (contact.Length <= 4)
            return "****";

        return "******" + contact[^4..];
    }

    /// <summary>
    /// Validates password meets complexity requirements:
    /// minimum 8 characters, uppercase, lowercase, digit, and special character.
    /// </summary>
    internal static string? ValidatePasswordComplexity(string password)
    {
        if (string.IsNullOrEmpty(password))
            return "Password is required.";
        if (password.Length < 8)
            return "Password must be at least 8 characters long.";
        if (!password.Any(char.IsUpper))
            return "Password must contain at least one uppercase letter.";
        if (!password.Any(char.IsLower))
            return "Password must contain at least one lowercase letter.";
        if (!password.Any(char.IsDigit))
            return "Password must contain at least one numeric digit.";
        if (!password.Any(c => !char.IsLetterOrDigit(c)))
            return "Password must contain at least one special character.";
        return null;
    }

    /// <summary>
    /// Generates OTP code. If static OTP mode is enabled in configuration,
    /// returns the configured static code (e.g. "000000"), otherwise generates a random 6-digit code.
    /// </summary>
    private string GenerateOtpCode()
    {
        var useStaticOtp = string.Equals(_configuration["Notifications:UseStaticOtp"], "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(_configuration["Otp:UseStaticOtp"], "true", StringComparison.OrdinalIgnoreCase);

        if (useStaticOtp)
        {
            var staticCode = _configuration["Notifications:StaticOtpCode"]
                ?? _configuration["Otp:StaticOtpCode"];

            if (!string.IsNullOrWhiteSpace(staticCode))
            {
                return staticCode.Trim();
            }

            return "000000";
        }

        return Random.Shared.Next(100000, 999999).ToString();
    }
}
