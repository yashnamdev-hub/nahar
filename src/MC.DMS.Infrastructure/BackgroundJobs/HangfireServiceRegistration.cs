using Hangfire;
using Hangfire.SqlServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MC.DMS.Infrastructure.BackgroundJobs;

/// <summary>
/// Extension methods for configuring Hangfire with SQL Server storage and registering background jobs.
/// </summary>
public static class HangfireServiceRegistration
{
    /// <summary>
    /// Adds Hangfire services with SQL Server storage to the DI container.
    /// </summary>
    public static IServiceCollection AddHangfireServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? configuration.GetConnectionString("WriteDb")
            ?? string.Empty;

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // Hangfire cannot function without a valid connection string.
            // Skip registration so the app can still start in dev/test.
            return services;
        }

        services.AddHangfire(config =>
        {
            config.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                  .UseSimpleAssemblyNameTypeSerializer()
                  .UseRecommendedSerializerSettings()
                  .UseSqlServerStorage(connectionString, new SqlServerStorageOptions
                  {
                      CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
                      SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
                      QueuePollInterval = TimeSpan.Zero,
                      UseRecommendedIsolationLevel = true,
                      DisableGlobalLocks = true
                  });
        });

        // Add the Hangfire server that processes background jobs
        services.AddHangfireServer(options =>
        {
            // Limit worker count to max 4 (or 2) so background jobs never starve HTTP/API requests or CPU cores
            options.WorkerCount = Math.Max(2, Math.Min(Environment.ProcessorCount, 4));
            options.Queues = new[] { "default", "retention", "escalation", "backup" };
        });

        // Register job classes as transient (Hangfire resolves them per execution)
        services.AddTransient<RetentionPolicyJob>();
        services.AddTransient<WorkflowEscalationJob>();
        services.AddTransient<BackupJob>();
        services.AddTransient<SessionCleanupJob>();

        return services;
    }

    /// <summary>
    /// Configures recurring Hangfire jobs with schedules from IConfiguration.
    /// Call this after the application has been built (in the middleware pipeline).
    /// </summary>
    public static void ConfigureRecurringJobs(IConfiguration configuration)
    {
        var manager = new RecurringJobManager();

        // Retention Policy Job — daily at 2:00 AM IST (UTC+5:30 => 20:30 UTC previous day)
        var retentionCron = configuration["BackgroundJobs:RetentionPolicy:Cron"]
            ?? Cron.Daily(20, 30);
        manager.AddOrUpdate<RetentionPolicyJob>(
            "retention-policy",
            job => job.ExecuteAsync(CancellationToken.None),
            retentionCron,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        // Workflow Escalation Job — hourly
        var escalationCron = configuration["BackgroundJobs:WorkflowEscalation:Cron"]
            ?? Cron.Hourly();
        manager.AddOrUpdate<WorkflowEscalationJob>(
            "workflow-escalation",
            job => job.ExecuteAsync(CancellationToken.None),
            escalationCron,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        // Backup Job (Incremental) — daily at 1:00 AM IST (19:30 UTC previous day)
        var incrementalBackupCron = configuration["BackgroundJobs:Backup:IncrementalCron"]
            ?? Cron.Daily(19, 30);
        manager.AddOrUpdate<BackupJob>(
            "backup-incremental",
            job => job.ExecuteIncrementalAsync(CancellationToken.None),
            incrementalBackupCron,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        // Backup Job (Full) — weekly on Sunday at 3:00 AM IST (Saturday 21:30 UTC)
        var fullBackupCron = configuration["BackgroundJobs:Backup:FullCron"]
            ?? Cron.Weekly(DayOfWeek.Saturday, 21, 30);
        manager.AddOrUpdate<BackupJob>(
            "backup-full",
            job => job.ExecuteFullAsync(CancellationToken.None),
            fullBackupCron,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        // Session Cleanup Job — every 30 minutes
        var sessionCleanupCron = configuration["BackgroundJobs:SessionCleanup:Cron"]
            ?? "*/30 * * * *";
        manager.AddOrUpdate<SessionCleanupJob>(
            "session-cleanup",
            job => job.ExecuteAsync(CancellationToken.None),
            sessionCleanupCron,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    }
}
