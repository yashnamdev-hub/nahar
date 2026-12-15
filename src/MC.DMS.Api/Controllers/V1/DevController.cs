using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Domain.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Development-only endpoints. Remove before production deployment.
/// </summary>
[ApiController]
[Route("api/v1/dev")]
[AllowAnonymous]
public class DevController : ControllerBase
{
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly IPasswordHasher _passwordHasher;

    public DevController(IDbConnectionFactory connectionFactory, IPasswordHasher passwordHasher)
    {
        _connectionFactory = connectionFactory;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// Resets the admin password to a known value. DEV ONLY.
    /// Usage: POST /api/v1/dev/reset-admin-password
    /// Body: { "newPassword": "Admin@123" }
    /// </summary>
    [HttpPost("reset-admin-password")]
    public async Task<IActionResult> ResetAdminPassword([FromBody] ResetPasswordRequest request)
    {
        var password = request.NewPassword ?? "Admin@123";
        var (hash, salt) = _passwordHasher.Hash(password);

        await using var connection = await _connectionFactory.CreateConnectionAsync();
        await using var cmd = new SqlCommand("""
            UPDATE Core.users
            SET spassword_hash = @hash,
                spassword_salt = @salt,
                dtupdated_at = GETDATE(),
                ifailed_login_attempts = 0,
                bis_locked = 0,
                dtlocked_until = NULL
            WHERE susername = 'admin'
            """, (SqlConnection)connection);

        cmd.Parameters.Add(new SqlParameter("@hash", SqlDbType.NVarChar, 500) { Value = hash });
        cmd.Parameters.Add(new SqlParameter("@salt", SqlDbType.NVarChar, 500) { Value = salt });

        var rows = await cmd.ExecuteNonQueryAsync();

        return Ok(new
        {
            message = $"Admin password reset to '{password}'. Hash: {hash[..20]}...",
            rowsAffected = rows
        });
    }

    /// <summary>
    /// Returns the current admin user details for debugging.
    /// </summary>
    [HttpGet("admin-info")]
    public async Task<IActionResult> GetAdminInfo()
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync();
        await using var cmd = new SqlCommand("""
            SELECT uid, susername, semail, sfull_name, spassword_hash, spassword_salt,
                   bis_active, bis_locked, ifailed_login_attempts, dtlocked_until
            FROM Core.users
            WHERE susername = 'admin'
            """, (SqlConnection)connection);

        await using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return Ok(new
            {
                id = reader.GetGuid(0),
                username = reader.GetString(1),
                email = reader.GetString(2),
                fullName = reader.GetString(3),
                passwordHashPrefix = reader.GetString(4)[..30] + "...",
                passwordSalt = reader.GetString(5),
                isActive = reader.GetBoolean(6),
                isLocked = reader.GetBoolean(7),
                failedAttempts = reader.GetInt32(8),
                lockedUntil = reader.IsDBNull(9) ? null : (DateTime?)reader.GetDateTime(9)
            });
        }

        return NotFound("Admin user not found");
    }
}

public record ResetPasswordRequest
{
    public string? NewPassword { get; init; }
}
