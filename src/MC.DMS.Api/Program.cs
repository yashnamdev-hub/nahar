using Hangfire;
using MC.DMS.Api.Middleware;
using MC.DMS.Application;
using MC.DMS.Infrastructure;
using MC.DMS.Infrastructure.BackgroundJobs;
using MC.DMS.Infrastructure.Search;
using Nest;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.Services.AddSingleton<Serilog.ILogger>(Log.Logger);

// Explicitly define the API URLs in Program.cs
var apiUrls = builder.Configuration["Urls"] ?? "http://localhost:5008;https://localhost:7265";
builder.WebHost.UseUrls(apiUrls.Split(';', StringSplitOptions.RemoveEmptyEntries));

// Configure Kestrel for large file uploads up to 2 GB
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MaxRequestBodySize = null; // Unbounded at server level; controller action attributes govern specific limits
    serverOptions.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(30);
    serverOptions.Limits.RequestHeadersTimeout = TimeSpan.FromMinutes(30);
});

// Configure IIS in-process server for large file uploads up to 4 GB
builder.Services.Configure<IISServerOptions>(options =>
{
    options.MaxRequestBodySize = 4294967295L; // 4 GB (IIS uint32 maximum allowed value)


});

// Configure FormOptions for multipart streaming up to 2 GB
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.ValueLengthLimit = int.MaxValue;
    options.MultipartBodyLengthLimit = 4294967295L; // 4 GB
    options.MultipartHeadersLengthLimit = int.MaxValue;
});

// Add CORS Policy for Frontend (http://localhost:4200)
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() 
    ?? new[] { "http://localhost:4200" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// Add services to the container.
builder.Services.Configure<HostOptions>(options =>
{
    options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;
});
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// Database is managed externally (MC_Ludhiyana_Db on SQL Server).
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    Console.WriteLine("Database connection configured.");
}
var elasticClient = app.Services.GetRequiredService<IElasticClient>();
var serilogLogger = app.Services.GetService<Serilog.ILogger>() ?? new LoggerConfiguration().WriteTo.Console().CreateLogger();
await ElasticSearchConfiguration.EnsureIndexCreatedAsync(elasticClient, builder.Configuration, serilogLogger);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
app.UseCors("AllowFrontend");
var storageProvider = builder.Configuration["Storage:Provider"];
if (string.Equals(storageProvider, "Local", StringComparison.OrdinalIgnoreCase))
{
    var localPath = builder.Configuration["Storage:LocalPath"] ?? "Uploads";
    var absolutePath = Path.Combine(Directory.GetCurrentDirectory(), localPath);
    if (!Directory.Exists(absolutePath))
    {
        Directory.CreateDirectory(absolutePath);
    }

    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(absolutePath),
        RequestPath = "/static/uploads"
    });
}
// 1. Global exception handler 
app.UseMiddleware<GlobalExceptionMiddleware>();

// 2. Rate limiting — sliding window (100 req/min per IP)
app.UseMiddleware<RateLimitMiddleware>();

// 3. IP whitelist enforcement
app.UseMiddleware<IpWhitelistMiddleware>();

// 4. JWT Authentication & Authorization
app.UseAuthentication();
app.UseAuthorization();

// 5. Audit logging —
app.UseMiddleware<AuditMiddleware>();

app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    DashboardTitle = "Nahar Developers DMS - Background Jobs",
});

HangfireServiceRegistration.ConfigureRecurringJobs(builder.Configuration);

app.MapControllers().RequireCors("AllowFrontend");
app.Lifetime.ApplicationStarted.Register(() =>
{
    var listeningUrls = app.Urls;
    if (listeningUrls != null && listeningUrls.Any())
    {
        foreach (var url in listeningUrls)
        {
            Log.Information("🚀 API is running and listening on: {Url}", url);
        }
    }
    else
    {
        Log.Information("🚀 API has started.");
    }
});
app.Run();