using MC.DMS.Domain.Interfaces;
using MC.DMS.Infrastructure.AI;
using MC.DMS.Infrastructure.BackgroundJobs;
using MC.DMS.Infrastructure.Caching;
using MC.DMS.Infrastructure.Messaging;
using MC.DMS.Infrastructure.Notifications;
using MC.DMS.Infrastructure.Persistence;
using MC.DMS.Infrastructure.Persistence.Repositories;
using MC.DMS.Infrastructure.Search;
using MC.DMS.Infrastructure.Security;
using MC.DMS.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MC.DMS.Infrastructure;

/// <summary>
/// Registers Infrastructure layer services into the DI container.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Database connection factory — singleton (thread-safe, reads config once)
        services.AddSingleton<IDbConnectionFactory, SqlConnectionFactory>();

        // Distributed caching — singleton (Redis multiplexer is thread-safe)
        services.AddSingleton<ICacheService, RedisCacheService>();

        // OTP verification — singleton (stateless, uses Redis)
        services.AddSingleton<IOtpService, RedisOtpService>();

        // Unit of Work — scoped (one transaction per request)
        services.AddScoped<IUnitOfWork, SqlUnitOfWork>();

        // Repositories — scoped (one instance per request)
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ISubCategoryRepository, SubCategoryRepository>();
        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<IDeedRecordRepository, DeedRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IDocumentAuditRepository, DocumentAuditRepository>();
        services.AddScoped<ILoginHistoryRepository, LoginHistoryRepository>();
        services.AddScoped<IWorkflowRepository, WorkflowRepository>();
        services.AddScoped<IShareLinkRepository, ShareLinkRepository>();
        services.AddScoped<IIpWhitelistRepository, IpWhitelistRepository>();
        services.AddScoped<INotificationLogRepository, NotificationLogRepository>();
        services.AddScoped<IRetentionPolicyRepository, RetentionPolicyRepository>();
        services.AddScoped<IWardRepository, WardRepository>();
        services.AddScoped<IZoneRepository, ZoneRepository>();
        services.AddScoped<IMasterRepository, MasterRepository>();
        services.AddScoped<IDocumentIndexRepository, DocumentIndexRepository>();
        services.AddScoped<IDocumentMetadataRepository, DocumentMetadataRepository>();

        // Security services — singleton (stateless, reads config per call)
        services.AddSingleton<IEncryptionService, AesEncryptionService>();

        // Storage — singleton (thread-safe operations)
        var storageProvider = configuration["Storage:Provider"];
        if (string.Equals(storageProvider, "Local", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IDocumentStorageService, LocalFileSystemStorageService>();
        }
        else
        {
            services.AddSingleton<IDocumentStorageService, MinioStorageService>();
        }

        // ElasticSearch — singleton client, scoped service (uses IDbConnectionFactory for fallback)
        services.AddElasticSearch(configuration);
        services.AddScoped<ISearchService, ElasticSearchService>();

        // OCR – singleton (PaddleOCR engine downloaded once at startup, Tesseract fallback)
        services.AddHttpClient("AzureDocumentIntelligence");
        services.AddSingleton<IOcrService, PaddleOcrService>();
        services.AddSingleton<TesseractOcrService>(); // Register Tesseract directly so MultilingualOcrEngine can resolve it if needed

        // AI services — Azure OpenAI classifier and summarizer with resilience pipeline
        services.AddAiServices(configuration);

        // Security services — JWT, sessions, 2FA, authentication middleware
        services.AddSecurityServices(configuration);

        // Hangfire background jobs — SQL Server storage, recurring job registration
        services.AddHangfireServices(configuration);

        // Notification services — WhatsApp, Email, SignalR in-app with retry logic
        services.AddNotificationServices(configuration);

        // RabbitMQ messaging — publisher + consumer hosted services
        services.AddRabbitMqMessaging(configuration);

        return services;
    }
}
