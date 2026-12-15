using Microsoft.Extensions.Configuration;
using Serilog;
using StackExchange.Redis;

namespace MC.DMS.Infrastructure.BackgroundJobs;

/// <summary>
/// Background job that removes expired sessions from Redis.
/// While Redis handles key expiration natively via TTL, this job performs
/// housekeeping on user session sets that may contain stale references.
/// </summary>
public sealed class SessionCleanupJob
{
    private readonly IConnectionMultiplexer _redis;
    private readonly IConfiguration _configuration;
    private readonly ILogger _logger;

    private const string SessionKeyPrefix = "session:";
    private const string UserSessionsKeyPrefix = "user_sessions:";

    public SessionCleanupJob(
        IConnectionMultiplexer redis,
        IConfiguration configuration,
        ILogger logger)
    {
        _redis = redis;
        _configuration = configuration;
        _logger = logger;
    }

    /// <summary>
    /// Scans user session sets and removes references to sessions that no longer exist in Redis.
    /// Scheduled to run every 30 minutes.
    /// </summary>
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        _logger.Information("SessionCleanupJob started.");

        try
        {
            var db = _redis.GetDatabase();
            var server = _redis.GetServers().FirstOrDefault();

            if (server is null)
            {
                _logger.Warning("SessionCleanupJob: No Redis server available.");
                return;
            }

            var cleanedSessions = 0;
            var cleanedSets = 0;

            // Scan for user_sessions:* keys to clean up stale session references
            await foreach (var key in server.KeysAsync(pattern: $"{UserSessionsKeyPrefix}*"))
            {
                ct.ThrowIfCancellationRequested();

                var members = await db.SetMembersAsync(key);

                foreach (var sessionId in members)
                {
                    if (sessionId.IsNullOrEmpty)
                        continue;

                    var sessionKey = $"{SessionKeyPrefix}{sessionId}";
                    var exists = await db.KeyExistsAsync(sessionKey);

                    if (!exists)
                    {
                        // Session has expired — remove the stale reference from the set
                        await db.SetRemoveAsync(key, sessionId);
                        cleanedSessions++;
                    }
                }

                // If the set is now empty, remove it
                var remaining = await db.SetLengthAsync(key);
                if (remaining == 0)
                {
                    await db.KeyDeleteAsync(key);
                    cleanedSets++;
                }
            }

            _logger.Information(
                "SessionCleanupJob completed. Removed {CleanedSessions} stale session references " +
                "and {CleanedSets} empty user session sets.",
                cleanedSessions, cleanedSets);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "SessionCleanupJob failed.");
            throw;
        }
    }
}
