using System.Net;
using System.Text.Json;
using MC.DMS.Domain.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Middleware;

/// <summary>
/// Middleware that checks the request IP against the active whitelist.
/// If IP whitelisting is enabled and the request IP is not in the whitelist, access is denied.
/// Uses Redis-cached whitelist with 1-hour TTL to avoid hitting the database on every request.
/// </summary>
public sealed class IpWhitelistMiddleware
{
    private static readonly Serilog.ILogger Log = Serilog.Log.ForContext<IpWhitelistMiddleware>();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly RequestDelegate _next;
    private readonly bool _isEnabled;

    public IpWhitelistMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _isEnabled = configuration.GetValue<bool>("Security:IpWhitelist:Enabled", false);
    }

    public async Task InvokeAsync(HttpContext context, IIpWhitelistRepository ipWhitelistRepository, ICacheService cacheService)
    {
        if (!_isEnabled)
        {
            await _next(context);
            return;
        }

        var remoteIp = GetClientIpAddress(context);

        if (string.IsNullOrEmpty(remoteIp))
        {
            Log.Warning("Unable to determine client IP address for request to {Path}", context.Request.Path);
            await WriteAccessDeniedAsync(context, "Unable to determine client IP address.");
            return;
        }

        // Check cached whitelist first
        var cachedWhitelist = await cacheService.GetAsync<IpWhitelistCache>("ip:whitelist");

        if (cachedWhitelist is not null)
        {
            if (IsIpInWhitelist(remoteIp, cachedWhitelist.AllowedIps))
            {
                await _next(context);
                return;
            }
        }
        else
        {
            // Cache miss — load from database
            var activeEntries = await ipWhitelistRepository.GetAllActiveAsync(context.RequestAborted);

            if (activeEntries.Count == 0)
            {
                // No whitelist entries means whitelisting is not actively configured — allow all
                await _next(context);
                return;
            }

            var allowedIps = activeEntries.Select(e => e.IpAddress).ToList();

            // Cache for 1 hour
            await cacheService.SetAsync("ip:whitelist",
                new IpWhitelistCache(allowedIps), TimeSpan.FromHours(1));

            if (IsIpInWhitelist(remoteIp, allowedIps))
            {
                await _next(context);
                return;
            }
        }

        Log.Warning("IP {IpAddress} denied access — not in whitelist. Path: {Path}",
            remoteIp, context.Request.Path);

        await WriteAccessDeniedAsync(context, "Access denied. Your IP address is not authorized.");
    }

    private static string? GetClientIpAddress(HttpContext context)
    {
        // Check X-Forwarded-For header first (for reverse proxy / load balancer scenarios)
        var forwardedFor = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrEmpty(forwardedFor))
        {
            // Take the first IP (original client)
            var firstIp = forwardedFor.Split(',', StringSplitOptions.TrimEntries)[0];
            if (IPAddress.TryParse(firstIp, out _))
            {
                return firstIp;
            }
        }

        return context.Connection.RemoteIpAddress?.ToString();
    }

    private static bool IsIpInWhitelist(string clientIp, IReadOnlyList<string> allowedIps)
    {
        if (!IPAddress.TryParse(clientIp, out var clientAddr))
            return false;

        foreach (var allowed in allowedIps)
        {
            if (IPAddress.TryParse(allowed, out var allowedAddr))
            {
                if (clientAddr.Equals(allowedAddr))
                    return true;

                // Handle IPv4-mapped IPv6 comparison
                if (clientAddr.IsIPv4MappedToIPv6 && allowedAddr.Equals(clientAddr.MapToIPv4()))
                    return true;
                if (allowedAddr.IsIPv4MappedToIPv6 && clientAddr.Equals(allowedAddr.MapToIPv4()))
                    return true;
            }
        }

        return false;
    }

    private static async Task WriteAccessDeniedAsync(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/problem+json";

        var problemDetails = new ProblemDetails
        {
            Type = "https://mc-ludhiana-dms.gov.in/errors/ip-not-whitelisted",
            Title = "IP Address Not Authorized",
            Status = StatusCodes.Status403Forbidden,
            Detail = detail,
            Instance = context.Request.Path,
            Extensions = { ["traceId"] = context.TraceIdentifier }
        };

        await context.Response.WriteAsync(
            JsonSerializer.Serialize(problemDetails, JsonOptions));
    }

    /// <summary>
    /// Internal cache model for IP whitelist entries.
    /// </summary>
    internal sealed record IpWhitelistCache(IReadOnlyList<string> AllowedIps);
}
