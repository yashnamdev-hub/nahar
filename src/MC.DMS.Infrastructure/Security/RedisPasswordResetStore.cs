using MC.DMS.Application.Interfaces;
using StackExchange.Redis;

namespace MC.DMS.Infrastructure.Security;

/// <summary>
/// Redis-backed implementation of IPasswordResetStore.
/// Stores password reset OTP sessions with a 10-minute TTL and tracks attempt counts & single-use reset tokens.
/// </summary>
public sealed class RedisPasswordResetStore : IPasswordResetStore
{
    private readonly IConnectionMultiplexer _redis;
    private static readonly TimeSpan CodeTtl = TimeSpan.FromMinutes(10);
    private const string KeyPrefix = "password_reset:";

    public RedisPasswordResetStore(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task StoreResetOtpAsync(Guid sessionId, int userId, string code, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{KeyPrefix}{sessionId}";

        var entries = new HashEntry[]
        {
            new("user_id", userId.ToString()),
            new("code", code),
            new("attempts", "0"),
            new("is_verified", "false"),
            new("reset_token", string.Empty),
            new("created_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
        };

        await db.HashSetAsync(key, entries);
        await db.KeyExpireAsync(key, CodeTtl);
    }

    public async Task<PasswordResetSession?> GetSessionAsync(Guid sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{KeyPrefix}{sessionId}";

        var entries = await db.HashGetAllAsync(key);
        if (entries.Length == 0)
            return null;

        var dict = entries.ToDictionary(
            e => e.Name.ToString(),
            e => e.Value.ToString());

        if (!dict.TryGetValue("user_id", out var userIdStr) || !int.TryParse(userIdStr, out var userId))
            return null;

        dict.TryGetValue("code", out var storedCode);
        storedCode ??= string.Empty;

        int attempts = 0;
        if (dict.TryGetValue("attempts", out var attemptsStr))
            int.TryParse(attemptsStr, out attempts);

        bool isVerified = false;
        if (dict.TryGetValue("is_verified", out var isVerifiedStr))
            bool.TryParse(isVerifiedStr, out isVerified);

        dict.TryGetValue("reset_token", out var resetToken);

        var createdAt = DateTime.UtcNow;
        if (dict.TryGetValue("created_at", out var createdAtStr) &&
            long.TryParse((string?)createdAtStr, out var epoch))
        {
            createdAt = DateTimeOffset.FromUnixTimeSeconds(epoch).UtcDateTime;
        }

        return new PasswordResetSession(userId, storedCode, attempts, isVerified, resetToken, createdAt);
    }

    public async Task IncrementAttemptsAsync(Guid sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{KeyPrefix}{sessionId}";
        await db.HashIncrementAsync(key, "attempts");
    }

    public async Task MarkAsVerifiedAsync(Guid sessionId, string resetToken, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{KeyPrefix}{sessionId}";

        var entries = new HashEntry[]
        {
            new("is_verified", "true"),
            new("reset_token", resetToken)
        };

        await db.HashSetAsync(key, entries);
        await db.KeyExpireAsync(key, CodeTtl);
    }

    public async Task InvalidateSessionAsync(Guid sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{KeyPrefix}{sessionId}";
        await db.KeyDeleteAsync(key);
    }
}
