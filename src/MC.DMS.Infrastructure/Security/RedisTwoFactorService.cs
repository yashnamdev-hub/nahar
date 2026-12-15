using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using StackExchange.Redis;

namespace MC.DMS.Infrastructure.Security;

/// <summary>
/// Redis-backed implementation of ITwoFactorService.
/// Stores 2FA codes with a 5-minute TTL and tracks attempt counts.
/// </summary>
public sealed class RedisTwoFactorService : ITwoFactorService
{
    private readonly IConnectionMultiplexer _redis;
    private static readonly TimeSpan CodeTtl = TimeSpan.FromMinutes(5);

    private const string TwoFactorKeyPrefix = "2fa:";

    public RedisTwoFactorService(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task StoreCodeAsync(Guid sessionId, int userId, string code, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{TwoFactorKeyPrefix}{sessionId}";

        var entries = new HashEntry[]
        {
            new("user_id", userId.ToString()),
            new("code", code),
            new("attempts", "0"),
            new("created_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
        };

        await db.HashSetAsync(key, entries);
        await db.KeyExpireAsync(key, CodeTtl);
    }

    public async Task<TwoFactorSession?> GetSessionAsync(Guid sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{TwoFactorKeyPrefix}{sessionId}";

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

        var createdAt = DateTime.UtcNow;
        if (dict.TryGetValue("created_at", out var createdAtStr) &&
            long.TryParse((string?)createdAtStr, out var epoch))
        {
            createdAt = DateTimeOffset.FromUnixTimeSeconds(epoch).UtcDateTime;
        }

        return new TwoFactorSession(userId, storedCode, attempts, createdAt);
    }

    public async Task IncrementAttemptsAsync(Guid sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{TwoFactorKeyPrefix}{sessionId}";
        await db.HashIncrementAsync(key, "attempts");
    }

    public async Task InvalidateSessionAsync(Guid sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"{TwoFactorKeyPrefix}{sessionId}";
        await db.KeyDeleteAsync(key);
    }
}
