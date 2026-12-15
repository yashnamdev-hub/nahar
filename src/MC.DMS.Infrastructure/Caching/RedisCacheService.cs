using System.Text.Json;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Serilog;
using StackExchange.Redis;

namespace MC.DMS.Infrastructure.Caching;

/// <summary>
/// Redis-based distributed cache service implementing ICacheService.
/// Provides caching for dashboard statistics (5-min TTL), IP whitelist (1-hour TTL),
/// 2FA codes (5-min expiration), and session storage (sliding expiration).
/// </summary>
public sealed class RedisCacheService : ICacheService, IDisposable
{
    private static readonly ILogger Log = Serilog.Log.ForContext<RedisCacheService>();

    private readonly IConnectionMultiplexer _connectionMultiplexer;
    private readonly JsonSerializerOptions _jsonOptions;

    /// <summary>
    /// Cache key prefixes for different domains.
    /// </summary>
    public static class Prefixes
    {
        public const string DashboardStats = "dashboard:stats:";
        public const string IpWhitelist = "ip:whitelist";
        public const string TwoFactorCode = "2fa:code:";
        public const string Session = "session:";
    }

    /// <summary>
    /// Standard TTL values for different cache domains.
    /// </summary>
    public static class Ttl
    {
        public static readonly TimeSpan DashboardStatistics = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan IpWhitelist = TimeSpan.FromHours(1);
        public static readonly TimeSpan TwoFactorCode = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan SessionDefault = TimeSpan.FromMinutes(30);
    }

    public RedisCacheService(IConfiguration configuration)
    {
        var connectionString = configuration["Redis:ConnectionString"]
            ?? configuration["ConnectionStrings:Redis"]
            ?? "localhost:6379";

        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;
        options.ConnectTimeout = 3000;

        try
        {
            _connectionMultiplexer = ConnectionMultiplexer.Connect(options);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to connect to Redis at {ConnectionString}. Caching operations will fallback to cache misses.", connectionString);
            _connectionMultiplexer = ConnectionMultiplexer.Connect(options);
        }

        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        Log.Information("Redis cache service initialized");
    }

    /// <summary>
    /// Internal constructor for testing with a provided IConnectionMultiplexer.
    /// </summary>
    internal RedisCacheService(IConnectionMultiplexer connectionMultiplexer)
    {
        _connectionMultiplexer = connectionMultiplexer;
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };
    }

    /// <inheritdoc />
    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        try
        {
            var db = _connectionMultiplexer.GetDatabase();
            var value = await db.StringGetAsync(key).ConfigureAwait(false);

            if (value.IsNullOrEmpty)
            {
                return null;
            }

            return JsonSerializer.Deserialize<T>((string)value!, _jsonOptions);
        }
        catch (RedisConnectionException ex)
        {
            Log.Warning(ex, "Redis connection failed for GET {Key}. Returning null (cache miss)", key);
            return null;
        }
        catch (JsonException ex)
        {
            Log.Warning(ex, "Failed to deserialize cached value for key {Key}. Removing corrupt entry", key);
            await RemoveAsync(key, ct).ConfigureAwait(false);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);

        if (ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), "TTL must be a positive duration.");
        }

        try
        {
            var db = _connectionMultiplexer.GetDatabase();
            var json = JsonSerializer.Serialize(value, _jsonOptions);
            await db.StringSetAsync(key, json, ttl).ConfigureAwait(false);
        }
        catch (RedisConnectionException ex)
        {
            Log.Warning(ex, "Redis connection failed for SET {Key}. Value not cached", key);
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        try
        {
            var db = _connectionMultiplexer.GetDatabase();
            await db.KeyDeleteAsync(key).ConfigureAwait(false);
        }
        catch (RedisConnectionException ex)
        {
            Log.Warning(ex, "Redis connection failed for DELETE {Key}", key);
        }
    }

    // --- Domain-specific convenience methods ---

    /// <summary>
    /// Gets cached dashboard statistics for a given scope (zone/department).
    /// </summary>
    public Task<T?> GetDashboardStatsAsync<T>(string scopeKey, CancellationToken ct = default) where T : class
    {
        return GetAsync<T>($"{Prefixes.DashboardStats}{scopeKey}", ct);
    }

    /// <summary>
    /// Caches dashboard statistics with the standard 5-minute TTL.
    /// </summary>
    public Task SetDashboardStatsAsync<T>(string scopeKey, T stats, CancellationToken ct = default) where T : class
    {
        return SetAsync($"{Prefixes.DashboardStats}{scopeKey}", stats, Ttl.DashboardStatistics, ct);
    }

    /// <summary>
    /// Gets the cached IP whitelist.
    /// </summary>
    public Task<T?> GetIpWhitelistAsync<T>(CancellationToken ct = default) where T : class
    {
        return GetAsync<T>(Prefixes.IpWhitelist, ct);
    }

    /// <summary>
    /// Caches the IP whitelist with a 1-hour TTL.
    /// </summary>
    public Task SetIpWhitelistAsync<T>(T whitelist, CancellationToken ct = default) where T : class
    {
        return SetAsync(Prefixes.IpWhitelist, whitelist, Ttl.IpWhitelist, ct);
    }

    /// <summary>
    /// Invalidates the cached IP whitelist (call on any whitelist change).
    /// </summary>
    public Task InvalidateIpWhitelistAsync(CancellationToken ct = default)
    {
        return RemoveAsync(Prefixes.IpWhitelist, ct);
    }

    /// <summary>
    /// Stores a 2FA verification code with 5-minute expiration.
    /// </summary>
    public Task Store2FACodeAsync(string userId, string code, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return SetAsync($"{Prefixes.TwoFactorCode}{userId}", new TwoFactorEntry(code), Ttl.TwoFactorCode, ct);
    }

    /// <summary>
    /// Retrieves the stored 2FA code for a user (null if expired or not found).
    /// </summary>
    public async Task<string?> Get2FACodeAsync(string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var entry = await GetAsync<TwoFactorEntry>($"{Prefixes.TwoFactorCode}{userId}", ct).ConfigureAwait(false);
        return entry?.Code;
    }

    /// <summary>
    /// Removes a 2FA code after successful verification.
    /// </summary>
    public Task Remove2FACodeAsync(string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return RemoveAsync($"{Prefixes.TwoFactorCode}{userId}", ct);
    }

    /// <summary>
    /// Stores session data with sliding expiration.
    /// </summary>
    public Task SetSessionAsync<T>(string sessionId, T sessionData, TimeSpan? slidingExpiration = null, CancellationToken ct = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        var ttl = slidingExpiration ?? Ttl.SessionDefault;
        return SetAsync($"{Prefixes.Session}{sessionId}", sessionData, ttl, ct);
    }

    /// <summary>
    /// Gets session data and refreshes the sliding expiration.
    /// </summary>
    public async Task<T?> GetSessionAsync<T>(string sessionId, TimeSpan? slidingExpiration = null, CancellationToken ct = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);

        var key = $"{Prefixes.Session}{sessionId}";
        var data = await GetAsync<T>(key, ct).ConfigureAwait(false);

        if (data is not null)
        {
            // Refresh the sliding expiration on access
            var ttl = slidingExpiration ?? Ttl.SessionDefault;
            try
            {
                var db = _connectionMultiplexer.GetDatabase();
                await db.KeyExpireAsync(key, ttl).ConfigureAwait(false);
            }
            catch (RedisConnectionException ex)
            {
                Log.Warning(ex, "Redis connection failed refreshing session TTL for {SessionId}", sessionId);
            }
        }

        return data;
    }

    /// <summary>
    /// Removes a session (logout / invalidation).
    /// </summary>
    public Task RemoveSessionAsync(string sessionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        return RemoveAsync($"{Prefixes.Session}{sessionId}", ct);
    }

    public void Dispose()
    {
        _connectionMultiplexer.Dispose();
    }

    /// <summary>
    /// Internal record for serializing 2FA codes.
    /// </summary>
    internal sealed record TwoFactorEntry(string Code);
}
