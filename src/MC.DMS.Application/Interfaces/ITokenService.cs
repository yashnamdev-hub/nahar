using MC.DMS.Domain.Entities;

namespace MC.DMS.Application.Interfaces;

/// <summary>
/// Service contract for JWT token generation, validation, and revocation.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Generates a JWT access token and a refresh token for the specified user.
    /// </summary>
    Task<TokenResult> GenerateTokensAsync(
        int userId,
        int roleId,
        int? zoneId,
        int? departmentId,
        CancellationToken ct = default);

    /// <summary>
    /// Validates a refresh token and returns the associated user identity.
    /// Returns null if the token is invalid or expired.
    /// </summary>
    Task<RefreshTokenIdentity?> ValidateRefreshTokenAsync(
        string refreshToken,
        CancellationToken ct = default);

    /// <summary>
    /// Revokes a refresh token, preventing further use.
    /// </summary>
    Task RevokeRefreshTokenAsync(string refreshToken, CancellationToken ct = default);
}

/// <summary>
/// Result of token generation containing both access and refresh tokens.
/// </summary>
public sealed record TokenResult(
    string AccessToken,
    string RefreshToken,
    DateTime ExpiresAt,
    string RoleName);

/// <summary>
/// Identity information extracted from a validated refresh token.
/// </summary>
public sealed record RefreshTokenIdentity(
    int UserId,
    int RoleId,
    int ZoneId,
    int DepartmentId);
