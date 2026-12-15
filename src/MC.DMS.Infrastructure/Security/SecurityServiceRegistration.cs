using System.Text;
using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

namespace MC.DMS.Infrastructure.Security;

/// <summary>
/// Extension methods for registering security services (JWT, sessions, 2FA) into DI.
/// </summary>
public static class SecurityServiceRegistration
{
    public static IServiceCollection AddSecurityServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Register Redis connection multiplexer (singleton)
        var redisConnectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";
        services.AddSingleton<IConnectionMultiplexer>(
            ConnectionMultiplexer.Connect(ConfigurationOptions.Parse((configuration.GetConnectionString("Redis") ?? "localhost:6379") + ",abortConnect=false")));

        // Register token service
        services.AddSingleton<ITokenService, JwtTokenService>();

        // Register session service
        services.AddSingleton<ISessionService, SessionService>();

        // Register 2FA service
        services.AddSingleton<ITwoFactorService, RedisTwoFactorService>();

        // Register password reset store
        services.AddSingleton<IPasswordResetStore, RedisPasswordResetStore>();

        // Register password hasher
        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();

        // Register file signature validator
        services.AddSingleton<IFileSignatureValidator, FileSignatureValidator>();

        // Configure JWT Bearer Authentication
        var jwtSecret = configuration["Jwt:Secret"]
            ?? throw new InvalidOperationException("Jwt:Secret configuration is required.");
        var jwtIssuer = configuration["Jwt:Issuer"] ?? "MC.DMS";
        var jwtAudience = configuration["Jwt:Audience"] ?? "MC.DMS.Client";

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            // Disable default claim type mapping so 'sub' stays as 'sub' (not mapped to ClaimTypes.NameIdentifier)
            options.MapInboundClaims = false;

            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtIssuer,
                ValidAudience = jwtAudience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
                ClockSkew = TimeSpan.FromSeconds(30)
            };

            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    // Validate session is still active (not idle-timed-out)
                    var sessionService = context.HttpContext.RequestServices
                        .GetRequiredService<ISessionService>();

                    var sessionId = context.HttpContext.Request.Headers["X-Session-Id"]
                        .FirstOrDefault();

                    if (!string.IsNullOrEmpty(sessionId))
                    {
                        var isActive = await sessionService.RefreshSessionAsync(sessionId);
                        if (!isActive)
                        {
                            context.Fail("Session has expired due to inactivity.");
                        }
                    }
                }
            };
        });

        services.AddAuthorization();

        return services;
    }
}
