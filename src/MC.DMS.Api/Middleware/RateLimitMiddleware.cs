using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Middleware;

/// <summary>
/// Sliding window rate limiter middleware. Limits requests to a configurable maximum
/// per IP address within a 1-minute window (default: 100 requests per minute).
/// Uses an in-memory concurrent dictionary with periodic cleanup.
/// </summary>
public sealed class RateLimitMiddleware
{
    private static readonly Serilog.ILogger Log = Serilog.Log.ForContext<RateLimitMiddleware>();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly RequestDelegate _next;
    private readonly int _maxRequestsPerWindow;
    private readonly TimeSpan _windowDuration;

    /// <summary>
    /// Concurrent dictionary storing request timestamps per IP.
    /// Key: IP address string, Value: sorted list of request timestamps.
    /// </summary>
    private readonly ConcurrentDictionary<string, SlidingWindow> _clients = new();

    /// <summary>
    /// Timer for periodic cleanup of stale entries.
    /// </summary>
    private readonly Timer _cleanupTimer;

    public RateLimitMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _maxRequestsPerWindow = configuration.GetValue("RateLimit:MaxRequestsPerMinute", 100);
        _windowDuration = TimeSpan.FromSeconds(configuration.GetValue("RateLimit:WindowSeconds", 60));

        // Clean up stale entries every 5 minutes
        _cleanupTimer = new Timer(CleanupStaleEntries, null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var clientIp = GetClientIpAddress(context);

        if (string.IsNullOrEmpty(clientIp))
        {
            // If we can't determine the IP, allow the request (fail-open for this edge case)
            await _next(context);
            return;
        }

        var window = _clients.GetOrAdd(clientIp, _ => new SlidingWindow());
        var now = DateTimeOffset.UtcNow;

        // Clean expired timestamps and check limit
        var requestCount = window.AddAndCount(now, _windowDuration);

        if (requestCount > _maxRequestsPerWindow)
        {
            Log.Warning("Rate limit exceeded for IP {IpAddress}. Count: {RequestCount}/{MaxRequests}",
                clientIp, requestCount, _maxRequestsPerWindow);

            var retryAfterSeconds = (int)Math.Ceiling(_windowDuration.TotalSeconds);
            context.Response.Headers["Retry-After"] = retryAfterSeconds.ToString();
            context.Response.Headers["X-RateLimit-Limit"] = _maxRequestsPerWindow.ToString();
            context.Response.Headers["X-RateLimit-Remaining"] = "0";

            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.ContentType = "application/problem+json";

            var problemDetails = new ProblemDetails
            {
                Type = "https://mc-ludhiana-dms.gov.in/errors/rate-limited",
                Title = "Rate Limit Exceeded",
                Status = StatusCodes.Status429TooManyRequests,
                Detail = $"You have exceeded the limit of {_maxRequestsPerWindow} requests per minute. Please retry after {retryAfterSeconds} seconds.",
                Instance = context.Request.Path,
                Extensions =
                {
                    ["traceId"] = context.TraceIdentifier,
                    ["retryAfterSeconds"] = retryAfterSeconds
                }
            };

            await context.Response.WriteAsync(
                JsonSerializer.Serialize(problemDetails, JsonOptions));
            return;
        }

        // Add rate limit headers for transparency
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-RateLimit-Limit"] = _maxRequestsPerWindow.ToString();
            context.Response.Headers["X-RateLimit-Remaining"] =
                Math.Max(0, _maxRequestsPerWindow - requestCount).ToString();
            return Task.CompletedTask;
        });

        await _next(context);
    }

    private static string? GetClientIpAddress(HttpContext context)
    {
        var forwardedFor = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrEmpty(forwardedFor))
        {
            var firstIp = forwardedFor.Split(',', StringSplitOptions.TrimEntries)[0];
            if (IPAddress.TryParse(firstIp, out _))
                return firstIp;
        }

        return context.Connection.RemoteIpAddress?.ToString();
    }

    private void CleanupStaleEntries(object? state)
    {
        var now = DateTimeOffset.UtcNow;
        var staleThreshold = now - _windowDuration - _windowDuration; // 2x window for safety margin

        foreach (var kvp in _clients)
        {
            if (kvp.Value.IsStale(staleThreshold))
            {
                _clients.TryRemove(kvp.Key, out _);
            }
        }
    }

    /// <summary>
    /// Thread-safe sliding window counter for a single IP address.
    /// </summary>
    internal sealed class SlidingWindow
    {
        private readonly object _lock = new();
        private readonly List<DateTimeOffset> _timestamps = new();

        /// <summary>
        /// Adds the current timestamp and returns the number of requests in the window.
        /// Also prunes expired timestamps.
        /// </summary>
        public int AddAndCount(DateTimeOffset now, TimeSpan windowDuration)
        {
            lock (_lock)
            {
                var windowStart = now - windowDuration;

                // Remove expired timestamps
                _timestamps.RemoveAll(t => t < windowStart);

                // Add current request
                _timestamps.Add(now);

                return _timestamps.Count;
            }
        }

        /// <summary>
        /// Returns true if all timestamps are older than the threshold (entry can be removed).
        /// </summary>
        public bool IsStale(DateTimeOffset threshold)
        {
            lock (_lock)
            {
                return _timestamps.Count == 0 || _timestamps[^1] < threshold;
            }
        }
    }
}
