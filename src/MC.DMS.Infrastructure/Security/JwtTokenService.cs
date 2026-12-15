using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

namespace MC.DMS.Infrastructure.Security;

/// <summary>
/// JWT token service that generates access + refresh tokens with role/zone/department claims.
/// Uses HMAC-SHA256 signing. Refresh tokens are stored in Redis for revocation support.
/// </summary>
public sealed class JwtTokenService : ITokenService
{
    private readonly IConfiguration _configuration;
    private readonly IConnectionMultiplexer _redis;
    private readonly string _secret;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _accessTokenExpirationMinutes;
    private readonly int _refreshTokenExpirationDays;

    private const string RefreshTokenKeyPrefix = "refresh_token:";

    public JwtTokenService(IConfiguration configuration, IConnectionMultiplexer redis)
    {
        _configuration = configuration;
        _redis = redis;

        _secret = _configuration["Jwt:Secret"]
            ?? throw new InvalidOperationException("Jwt:Secret configuration is required.");
        _issuer = _configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Jwt:Issuer configuration is required.");
        _audience = _configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Jwt:Audience configuration is required.");

        _accessTokenExpirationMinutes = int.TryParse(
            _configuration["Jwt:AccessTokenExpirationMinutes"], out var minutes) ? minutes : 30;
        _refreshTokenExpirationDays = int.TryParse(
            _configuration["Jwt:RefreshTokenExpirationDays"], out var days) ? days : 7;
    }

    public async Task<TokenResult> GenerateTokensAsync(
        int userId,
        int roleId,
        int? zoneId,
        int? departmentId,
        CancellationToken ct = default)
    {
        var expiresAt = DateTime.UtcNow.AddMinutes(_accessTokenExpirationMinutes);

        // Build claims for the access token
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim("role", roleId.ToString()),
            new Claim("zone_id", (zoneId ?? 0).ToString()),
            new Claim("department_id", (departmentId ?? 0).ToString()),
            new Claim(JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(DateTime.UtcNow).ToUnixTimeSeconds().ToString(),
                ClaimValueTypes.Integer64)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);

        // Generate a cryptographically secure refresh token
        var refreshToken = GenerateRefreshToken();

        // Store refresh token in Redis with expiration
        var db = _redis.GetDatabase();
        var refreshData = $"{userId}|{roleId}|{zoneId ?? 0}|{departmentId ?? 0}";
        await db.StringSetAsync(
            $"{RefreshTokenKeyPrefix}{refreshToken}",
            refreshData,
            TimeSpan.FromDays(_refreshTokenExpirationDays));

        return new TokenResult(accessToken, refreshToken, expiresAt, roleId.ToString());
    }

    public async Task<RefreshTokenIdentity?> ValidateRefreshTokenAsync(
        string refreshToken,
        CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var value = await db.StringGetAsync($"{RefreshTokenKeyPrefix}{refreshToken}");

        if (value.IsNullOrEmpty)
            return null;

        var parts = value.ToString().Split('|');
        if (parts.Length != 4)
            return null;

        // userId and roleId are always required integers
        if (!int.TryParse(parts[0], out var userId) ||
            !int.TryParse(parts[1], out var roleId))
        {
            return null;
        }

        // zone/department may be stored as "null" for roles like Dept Admin or Super Admin
        if (!int.TryParse(parts[2], out var zoneId)) zoneId = 0;
        if (!int.TryParse(parts[3], out var departmentId)) departmentId = 0;

        return new RefreshTokenIdentity(userId, roleId, zoneId, departmentId);
    }

    public async Task RevokeRefreshTokenAsync(string refreshToken, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        await db.KeyDeleteAsync($"{RefreshTokenKeyPrefix}{refreshToken}");
    }

    private static string GenerateRefreshToken()
    {
        var randomBytes = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);
        return Convert.ToBase64String(randomBytes);
    }
}
