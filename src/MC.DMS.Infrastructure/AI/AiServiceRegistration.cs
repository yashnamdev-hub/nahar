using MC.DMS.Domain.Interfaces;
using MC.DMS.Infrastructure.Persistence.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// Extension methods for registering AI services (classification, summarization) into DI
/// with resilience pipeline (retry + circuit breaker) for Azure OpenAI calls.
/// </summary>
public static class AiServiceRegistration
{
    public static IServiceCollection AddAiServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Register Gemini Document Classifier with a named HttpClient and resilience pipeline
        services.AddHttpClient<IDocumentClassifier, GeminiDocumentClassifier>("Gemini-Classifier")
            .AddStandardResilienceHandler(options =>
            {
                // Development mode / free tier: fail fast on 429 (MaxRetryAttempts must be >= 1 for options validation)
                options.Retry.MaxRetryAttempts = 1;
                options.Retry.Delay = TimeSpan.FromMilliseconds(1);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(5);
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
            });

        // Register AzureOpenAI Summarizer with a named HttpClient and resilience pipeline
        services.AddHttpClient<IDocumentSummarizer, AzureOpenAISummarizer>("AzureOpenAI-Summarizer")
            .AddStandardResilienceHandler(options =>
            {
                // Retry: exponential backoff with jitter, max 3 attempts
                options.Retry.MaxRetryAttempts = 3;
                options.Retry.Delay = TimeSpan.FromSeconds(1);
                options.Retry.BackoffType = DelayBackoffType.Exponential;
                options.Retry.UseJitter = true;

                // Circuit Breaker: open after 5 failures in 90s sampling window
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(90);
                options.CircuitBreaker.FailureRatio = 0.5;
                options.CircuitBreaker.MinimumThroughput = 5;
                options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(30);

                // Total request timeout
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(90);

                // Per-attempt timeout (summarization may take longer)
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(45);
            });

        // Register Step 2 Image Preprocessing & Gatekeeping service
        services.AddSingleton<IImagePreprocessor, ImagePreprocessingService>();

        // Register Python PaddleOCR HTTP Sidecar Client
        services.AddHttpClient<PythonPaddleOcrClient>();

        // Register Step 3 Multilingual OCR Engine & Document Classifier
        services.AddSingleton<IOcrProcessingService, MultilingualOcrEngine>();

        // Register Step 3 ADO.NET OCR Repository for persisting results
        services.AddScoped<IOcrResultRepository, AdoOcrRepository>();

        // Register Step 4 & 5 ADO.NET AI Result Repository for persisting LLM insights
        services.AddScoped<IAiResultRepository, AdoAiResultRepository>();

        var aiProvider = configuration["AI:Provider"] ?? "Ollama";
        if (string.Equals(aiProvider, "Ollama", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<IDocumentMetadataExtractor, OllamaDocumentMetadataExtractor>("Ollama-MetadataExtractor")
                .ConfigureHttpClient(client =>
                {
                    client.Timeout = TimeSpan.FromSeconds(180);
                });
        }
        else
        {
            // Register Gemini Document Metadata Extractor with resilience pipeline
            services.AddHttpClient<IDocumentMetadataExtractor, GeminiDocumentMetadataExtractor>("Gemini-MetadataExtractor")
                .AddStandardResilienceHandler(options =>
                {
                    options.Retry.MaxRetryAttempts = 1;
                    options.Retry.Delay = TimeSpan.FromMilliseconds(1);
                    options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(90);
                    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);
                    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(60);
                });
        }

        return services;
    }
}
