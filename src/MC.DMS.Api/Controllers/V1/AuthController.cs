using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Handles user authentication, 2FA verification, token refresh, logout, and password changes.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IAuthService authService, ILogger<AuthController> logger)
    {
        _authService = authService;
        _logger = logger;
    }

    /// <summary>
    /// Authenticate with username and password. On success, initiates 2FA verification flow.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status423Locked)]
    public async Task<IActionResult> Login([FromBody] LoginRequestDto request, CancellationToken ct)
    {
        _logger.LogInformation("Login attempt for user {Username}", request.Username);

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await _authService.LoginAsync(request.Username, request.Password, ipAddress, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Login failed for user {Username}: {Error}", request.Username, result.Error);

            if (result.Error!.Contains("locked", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/account-locked",
                    title: "Account Locked",
                    detail: result.Error,
                    statusCode: StatusCodes.Status423Locked);
            }

            if (result.Error.Contains("expired", StringComparison.OrdinalIgnoreCase))
            {
                return Problem(
                    type: "https://mc-ludhiana-dms.gov.in/errors/password-expired",
                    title: "Password Expired",
                    detail: result.Error,
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/authentication-failed",
                title: "Authentication Failed",
                detail: "Invalid username or password.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var response = new LoginResponseDto(
            result.Value.SessionId,
            result.Value.MaskedContact,
            result.Value.Channel);

        return Ok(response);
    }

    /// <summary>
    /// Verify the 6-digit 2FA code. On success, returns JWT access and refresh tokens.
    /// </summary>
    [HttpPost("verify-2fa")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthTokenResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Verify2FA([FromBody] Verify2FARequestDto request, CancellationToken ct)
    {
        _logger.LogInformation("2FA verification attempt for session {SessionId}", request.SessionId);

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await _authService.Verify2FAAsync(request.SessionId, request.Code, ipAddress, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("2FA verification failed for session {SessionId}: {Error}", request.SessionId, result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/2fa-verification-failed",
                title: "Verification Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var response = new AuthTokenResponseDto(
            result.Value.AccessToken,
            result.Value.RefreshToken,
            result.Value.ExpiresAt,
            result.Value.UserId,
            result.Value.FullName,
            result.Value.Role,
            result.Value.SessionId);

        return Ok(response);
    }

    /// <summary>
    /// Resend the 6-digit 2FA code for an active session.
    /// </summary>
    [HttpPost("resend-2fa")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Resend2FA([FromBody] Resend2FARequestDto request, CancellationToken ct)
    {
        _logger.LogInformation("2FA resend attempt for session {SessionId}", request.SessionId);

        var result = await _authService.Resend2FAAsync(request.SessionId, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("2FA resend failed for session {SessionId}: {Error}", request.SessionId, result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/2fa-resend-failed",
                title: "Resend Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new LoginResponseDto(
            result.Value.SessionId,
            result.Value.MaskedContact,
            result.Value.Channel);

        return Ok(response);
    }

    /// <summary>
    /// Refresh the access token using a valid refresh token.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthTokenResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequestDto request, CancellationToken ct)
    {
        _logger.LogDebug("Token refresh requested");

        var result = await _authService.RefreshTokenAsync(request.RefreshToken, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Token refresh failed: {Error}", result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/token-refresh-failed",
                title: "Token Refresh Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var response = new AuthTokenResponseDto(
            result.Value.AccessToken,
            result.Value.RefreshToken,
            result.Value.ExpiresAt,
            result.Value.UserId,
            result.Value.FullName,
            result.Value.Role,
            result.Value.SessionId);

        return Ok(response);
    }

    /// <summary>
    /// Invalidate the current user session and log out.
    /// </summary>
    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout([FromBody] LogoutRequestDto request, CancellationToken ct)
    {
        var userIdClaim = User.FindFirst("sub")?.Value ?? User.FindFirst("UserId")?.Value;
        if (!int.TryParse(userIdClaim, out var userId))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/unauthorized",
                title: "Unauthorized",
                detail: "User identity could not be resolved.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        _logger.LogInformation("User {UserId} logging out", userId);

        var result = await _authService.LogoutAsync(userId, request.RefreshToken, request.LoginHistoryId, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Logout failed for user {UserId}: {Error}", userId, result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/logout-failed",
                title: "Logout Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Change the current user's password with complexity validation.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequestDto request, CancellationToken ct)
    {
        var userIdClaim = User.FindFirst("sub")?.Value ?? User.FindFirst("UserId")?.Value;
        if (!int.TryParse(userIdClaim, out var userId))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/unauthorized",
                title: "Unauthorized",
                detail: "User identity could not be resolved.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        _logger.LogInformation("Password change requested by user {UserId}", userId);

        var result = await _authService.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Password change failed for user {UserId}: {Error}", userId, result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/password-change-failed",
                title: "Password Change Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Initiate forgot password flow by generating an OTP and sending via Email/WhatsApp.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ForgotPasswordResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequestDto request, CancellationToken ct)
    {
        _logger.LogInformation("Forgot password requested for {UsernameOrEmail}", request.UsernameOrEmail);

        var result = await _authService.ForgotPasswordAsync(request.UsernameOrEmail, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Forgot password failed for {UsernameOrEmail}: {Error}", request.UsernameOrEmail, result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/forgot-password-failed",
                title: "Forgot Password Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new ForgotPasswordResponseDto(
            result.Value.SessionId,
            result.Value.MaskedContact,
            result.Value.Channel);

        return Ok(response);
    }

    /// <summary>
    /// Verify 6-digit password reset OTP code.
    /// </summary>
    [HttpPost("verify-reset-otp")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(VerifyResetOtpResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyResetOtp([FromBody] VerifyResetOtpRequestDto request, CancellationToken ct)
    {
        _logger.LogInformation("Verifying password reset OTP for session {SessionId}", request.SessionId);

        var result = await _authService.VerifyResetOtpAsync(request.SessionId, request.Code, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Password reset OTP verification failed for session {SessionId}: {Error}", request.SessionId, result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/verify-reset-otp-failed",
                title: "Verification Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var response = new VerifyResetOtpResponseDto(
            result.Value.SessionId,
            result.Value.ResetToken);

        return Ok(response);
    }

    /// <summary>
    /// Reset user password using verified reset token.
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestDto request, CancellationToken ct)
    {
        _logger.LogInformation("Resetting password for session {SessionId}", request.SessionId);

        var result = await _authService.ResetPasswordAsync(
            request.SessionId, request.ResetToken, request.NewPassword, request.ConfirmPassword, ct);

        if (result.IsFailure)
        {
            _logger.LogWarning("Password reset failed for session {SessionId}: {Error}", request.SessionId, result.Error);

            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/reset-password-failed",
                title: "Password Reset Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return NoContent();
    }

    /// <summary>
    /// Get database-driven navigation menu items and route permissions for the authenticated user's role.
    /// </summary>
    [HttpGet("my-menus")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<MenuPermissionRecord>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyMenus(
        [FromServices] IMasterRepository masterRepository,
        CancellationToken ct)
    {
        var roleClaim = User.FindFirst("role")?.Value
            ?? User.FindFirst("role_id")?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        if (!int.TryParse(roleClaim, out var roleId) || roleId <= 0)
        {
            // Fallback map if role claim is a string name
            var normalized = (roleClaim ?? string.Empty).Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "");
            roleId = normalized switch
            {
                "superadmin" => 1,
                "departmentadmin" or "zonaladmin" => 2,
                "departmenthod" or "departmenthead" => 3,
                "departmentmaker" => 4,
                "departmentchecker" => 5,
                "agencyadmin" => 6,
                "agencymaker" => 7,
                "agencychecker" => 8,
                "supervisor" => 9,
                _ => 0
            };
        }

        if (roleId <= 0)
        {
            return Ok(Array.Empty<MenuPermissionRecord>());
        }

        int? userId = int.TryParse(User.FindFirst("sub")?.Value, out var uid) ? uid : null;
        var menus = await masterRepository.GetMenusByRoleAsync(roleId, userId, ct);
        return Ok(menus);
    }
}
