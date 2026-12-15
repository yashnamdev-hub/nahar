using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Middleware;

/// <summary>
/// Global exception handling middleware that catches unhandled exceptions and returns
/// RFC 7807 Problem Details responses. Ensures no stack traces leak to clients.
/// </summary>
public sealed class GlobalExceptionMiddleware
{
    private static readonly Serilog.ILogger Log = Serilog.Log.ForContext<GlobalExceptionMiddleware>();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly RequestDelegate _next;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionMiddleware(RequestDelegate next, IHostEnvironment environment)
    {
        _next = next;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (ValidationException ex)
        {
            Log.Warning(ex, "Validation failure for {Method} {Path}",
                context.Request.Method, context.Request.Path);

            await WriteProblemDetailsAsync(context, new ProblemDetails
            {
                Type = "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                Title = "Validation Failed",
                Status = StatusCodes.Status400BadRequest,
                Detail = "One or more validation errors occurred.",
                Instance = context.Request.Path,
                Extensions =
                {
                    ["traceId"] = context.TraceIdentifier,
                    ["errors"] = ex.Errors
                        .GroupBy(e => e.PropertyName)
                        .ToDictionary(
                            g => g.Key,
                            g => g.Select(e => e.ErrorMessage).ToArray())
                }
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.Warning("Unauthorized access attempt for {Method} {Path}: {Message}",
                context.Request.Method, context.Request.Path, ex.Message);

            await WriteProblemDetailsAsync(context, new ProblemDetails
            {
                Type = "https://mc-ludhiana-dms.gov.in/errors/access-denied",
                Title = "Access Denied",
                Status = StatusCodes.Status403Forbidden,
                Detail = "Insufficient permissions to perform this action.",
                Instance = context.Request.Path,
                Extensions = { ["traceId"] = context.TraceIdentifier }
            });
        }
        catch (KeyNotFoundException ex)
        {
            Log.Warning("Resource not found for {Method} {Path}: {Message}",
                context.Request.Method, context.Request.Path, ex.Message);

            await WriteProblemDetailsAsync(context, new ProblemDetails
            {
                Type = "https://mc-ludhiana-dms.gov.in/errors/not-found",
                Title = "Resource Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = ex.Message,
                Instance = context.Request.Path,
                Extensions = { ["traceId"] = context.TraceIdentifier }
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            Log.Warning("Rate limit exceeded for {Method} {Path}",
                context.Request.Method, context.Request.Path);

            context.Response.Headers["Retry-After"] = "60";

            await WriteProblemDetailsAsync(context, new ProblemDetails
            {
                Type = "https://mc-ludhiana-dms.gov.in/errors/rate-limited",
                Title = "Rate Limit Exceeded",
                Status = StatusCodes.Status429TooManyRequests,
                Detail = "Too many requests. Please retry after the specified period.",
                Instance = context.Request.Path,
                Extensions = { ["traceId"] = context.TraceIdentifier }
            });
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected — no response needed
            Log.Debug("Request cancelled by client for {Method} {Path}",
                context.Request.Method, context.Request.Path);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception for {Method} {Path}",
                context.Request.Method, context.Request.Path);

            var detail = _environment.IsDevelopment()
                ? ex.ToString()
                : "An unexpected error occurred. Please contact support if the problem persists.";

            await WriteProblemDetailsAsync(context, new ProblemDetails
            {
                Type = "https://mc-ludhiana-dms.gov.in/errors/internal-error",
                Title = "Internal Server Error",
                Status = StatusCodes.Status500InternalServerError,
                Detail = detail,
                Instance = context.Request.Path,
                Extensions = { ["traceId"] = context.TraceIdentifier }
            });
        }
    }

    private static async Task WriteProblemDetailsAsync(HttpContext context, ProblemDetails problemDetails)
    {
        if (context.Response.HasStarted)
        {
            Log.Warning("Response already started — cannot write ProblemDetails for {Path}", context.Request.Path);
            return;
        }

        context.Response.StatusCode = problemDetails.Status ?? StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";

        await context.Response.WriteAsync(
            JsonSerializer.Serialize(problemDetails, JsonOptions));
    }
}
