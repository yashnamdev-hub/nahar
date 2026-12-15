using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using MC.DMS.Domain.Interfaces;

namespace MC.DMS.Api.Middleware;

/// <summary>
/// Middleware that logs every HTTP request to the audit_logs table.
/// Captures user ID (from JWT claims), IP address, user agent, request method/path,
/// response status code, and request duration.
/// </summary>
public sealed class AuditMiddleware
{
    private static readonly Serilog.ILogger Log = Serilog.Log.ForContext<AuditMiddleware>();

    private readonly RequestDelegate _next;

    /// <summary>
    /// Paths that are excluded from audit logging (health checks, static files, etc.)
    /// </summary>
    private static readonly string[] ExcludedPaths =
    [
        "/health",
        "/hangfire",
        "/favicon.ico"
    ];

    public AuditMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IAuditLogRepository auditLogRepository)
    {
        var path = context.Request.Path.Value ?? "/";

        // Skip audit logging for excluded paths
        if (IsExcludedPath(path))
        {
            await _next(context);
            return;
        }

        var stopwatch = Stopwatch.StartNew();

        // Execute the request pipeline
        await _next(context);

        stopwatch.Stop();

        // Fire-and-forget audit log — don't block the response for audit persistence
        _ = LogAuditEntryAsync(context, path, stopwatch.ElapsedMilliseconds, auditLogRepository);
    }

    private static async Task LogAuditEntryAsync(
        HttpContext context,
        string path,
        long durationMs,
        IAuditLogRepository auditLogRepository)
    {
        try
        {
            var userId = GetUserIdFromClaims(context.User);
            var ipAddress = GetClientIpAddress(context);
            var userAgent = context.Request.Headers.UserAgent.ToString();
            var method = context.Request.Method;
            var statusCode = context.Response.StatusCode;

            var details = System.Text.Json.JsonSerializer.Serialize(new
            {
                method,
                path,
                statusCode,
                durationMs,
                queryString = context.Request.QueryString.HasValue
                    ? context.Request.QueryString.Value
                    : null
            });

            await auditLogRepository.InsertAsync(
                userId: userId,
                action: $"{method} {path}",
                entityType: "HttpRequest",
                entityId: null,
                details: details,
                ipAddress: ipAddress,
                userAgent: string.IsNullOrEmpty(userAgent) ? null : userAgent,
                ct: default);
        }
        catch (Exception ex)
        {
            // Audit logging failure should never break the request pipeline
            Log.Error(ex, "Failed to write audit log for {Path}", path);
        }
    }

    private static int? GetUserIdFromClaims(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
            return null;

        var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)
                       ?? user.FindFirst("sub");

        if (userIdClaim is not null && int.TryParse(userIdClaim.Value, out var userId))
            return userId;

        return null;
    }

    private static string? GetClientIpAddress(HttpContext context)
    {
        // Check X-Forwarded-For header first (for reverse proxy scenarios)
        var forwardedFor = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrEmpty(forwardedFor))
        {
            var firstIp = forwardedFor.Split(',', StringSplitOptions.TrimEntries)[0];
            if (IPAddress.TryParse(firstIp, out _))
                return firstIp;
        }

        return context.Connection.RemoteIpAddress?.ToString();
    }

    private static bool IsExcludedPath(string path)
    {
        foreach (var excluded in ExcludedPaths)
        {
            if (path.StartsWith(excluded, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
