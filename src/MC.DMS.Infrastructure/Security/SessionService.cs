using MC.DMS.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using StackExchange.Redis;

namespace MC.DMS.Infrastructure.Security;

/// <summary>
/// Redis-backed session service with sliding expiration and idle timeout detection.
/// </summary>
public sealed class SessionService : ISessionService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly TimeSpan _slidingExpiration;
    private readonly TimeSpan _idleTimeout;

    private const string SessionKeyPrefix = "session:";
    private const string UserSessionsKeyPrefix = "user_sessions:";

    public SessionService(IConfiguration configuration, IConnectionMultiplexer redis)
    {
        _redis = redis;

        var slidingMinutes = int.TryParse(
            configuration["Session:SlidingExpirationMinutes"], out var sm) ? sm : 60;
        _slidingExpiration = TimeSpan.FromMinutes(slidingMinutes);

        var idleMinutes = int.TryParse(
            configuration["Session:IdleTimeoutMinutes"], out var im) ? im : 30;
        _idleTimeout = TimeSpan.FromMinutes(idleMinutes);
    }

    public async Task<string> CreateSessionAsync(
        int userId, int roleId, int? zoneId, int? departmentId, CancellationToken ct = default)
    {
        var sessionId = Guid.NewGuid().ToString("N");
        var db = _redis.GetDatabase();

        var sessionData = new HashEntry[]
        {
            new("user_id", userId.ToString()),
            new("role_id", roleId.ToString()),
            new("zone_id", (zoneId ?? 0).ToString()),
            new("department_id", (departmentId ?? 0).ToString()),
            new("created_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString()),
            new("last_activity", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
        };

        var sessionKey = $"{SessionKeyPrefix}{sessionId}";
        await db.HashSetAsync(sessionKey, sessionData);
        await db.KeyExpireAsync(sessionKey, _slidingExpiration);

        // Track session in user's session set for bulk invalidation
        var userSessionsKey = $"{UserSessionsKeyPrefix}{userId}";
        await db.SetAddAsync(userSessionsKey, sessionId);
        // Set a generous TTL on the user sessions set (longer than max session lifetime)
        await db.KeyExpireAsync(userSessionsKey, TimeSpan.FromDays(30));

        return sessionId;
    }

    public async Task<bool> RefreshSessionAsync(string sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var sessionKey = $"{SessionKeyPrefix}{sessionId}";

        if (!await db.KeyExistsAsync(sessionKey))
            return false;

        // Check idle timeout: if last activity is too far in the past, invalidate
        var lastActivityStr = await db.HashGetAsync(sessionKey, "last_activity");
        if (lastActivityStr.IsNullOrEmpty)
            return false;

        if (long.TryParse((string?)lastActivityStr, out var lastActivityEpoch))
        {
            var lastActivity = DateTimeOffset.FromUnixTimeSeconds(lastActivityEpoch);
            var elapsed = DateTimeOffset.UtcNow - lastActivity;

            if (elapsed > _idleTimeout)
            {
                // Session has been idle too long — invalidate it
                await InvalidateSessionAsync(sessionId, ct);
                return false;
            }
        }

        // Update last activity and reset sliding expiration
        await db.HashSetAsync(sessionKey, "last_activity",
            DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
        await db.KeyExpireAsync(sessionKey, _slidingExpiration);

        return true;
    }

    public async Task<bool> IsSessionActiveAsync(string sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var sessionKey = $"{SessionKeyPrefix}{sessionId}";

        if (!await db.KeyExistsAsync(sessionKey))
            return false;

        // Verify idle timeout hasn't been exceeded
        var lastActivityStr = await db.HashGetAsync(sessionKey, "last_activity");
        if (lastActivityStr.IsNullOrEmpty)
            return false;

        if (long.TryParse((string?)lastActivityStr, out var lastActivityEpoch))
        {
            var lastActivity = DateTimeOffset.FromUnixTimeSeconds(lastActivityEpoch);
            var elapsed = DateTimeOffset.UtcNow - lastActivity;

            if (elapsed > _idleTimeout)
            {
                await InvalidateSessionAsync(sessionId, ct);
                return false;
            }
        }

        return true;
    }

    public async Task InvalidateSessionAsync(string sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var sessionKey = $"{SessionKeyPrefix}{sessionId}";

        // Retrieve user_id to remove from user sessions set
        var userId = await db.HashGetAsync(sessionKey, "user_id");
        if (!userId.IsNullOrEmpty)
        {
            var userSessionsKey = $"{UserSessionsKeyPrefix}{userId}";
            await db.SetRemoveAsync(userSessionsKey, sessionId);
        }

        await db.KeyDeleteAsync(sessionKey);
    }

    public async Task InvalidateAllUserSessionsAsync(int userId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var userSessionsKey = $"{UserSessionsKeyPrefix}{userId}";

        var sessionIds = await db.SetMembersAsync(userSessionsKey);

        foreach (var sessionId in sessionIds)
        {
            if (!sessionId.IsNullOrEmpty)
            {
                await db.KeyDeleteAsync($"{SessionKeyPrefix}{sessionId}");
            }
        }

        await db.KeyDeleteAsync(userSessionsKey);
    }
}
