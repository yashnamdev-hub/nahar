namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Response DTO containing JWT tokens after successful 2FA verification or token refresh.
/// </summary>
public sealed record AuthTokenResponseDto(
    string AccessToken,
    string RefreshToken,
    DateTime ExpiresAt,
    int UserId,
    string FullName,
    string Role,
    string? SessionId = null);
