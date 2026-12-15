using FluentValidation;
using MC.DMS.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace MC.DMS.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers all Application layer services using Clean Architecture.
    /// Each feature area has a dedicated service class injected directly into controllers.
    /// No dispatcher, no reflection-based handler scanning, no FrozenDictionary.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        // Register all FluentValidation validators from this assembly
        services.AddValidatorsFromAssembly(assembly);

        // ─── Application Services ────────────────────────────────────────────────
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IDocumentService, DocumentService>();
        services.AddScoped<IWorkflowService, WorkflowService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IDeedService, DeedService>();
        services.AddScoped<IAiService, AiService>();
        services.AddScoped<IAttendanceService, AttendanceService>();
        services.AddScoped<INotificationAppService, NotificationAppService>();
        services.AddScoped<IDocumentIndexExcelService, DocumentIndexExcelService>();
        services.AddScoped<IDocumentAuditService, DocumentAuditService>();
        services.AddSingleton<DocumentSegregationStatusTracker>();
        services.AddScoped<IDocumentSegregationService, DocumentSegregationService>();

        return services;
    }
}
