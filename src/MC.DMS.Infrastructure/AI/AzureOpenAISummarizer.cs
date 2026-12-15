using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// Azure OpenAI-powered document summarizer with bilingual support (English, Punjabi, or both).
/// </summary>
public sealed class AzureOpenAISummarizer : IDocumentSummarizer
{
    private readonly HttpClient _httpClient;
    private readonly string _endpoint;
    private readonly string _deploymentName;
    private readonly string _apiKey;
    private readonly ILogger _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public AzureOpenAISummarizer(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger logger)
    {
        _httpClient = httpClient;
        _endpoint = configuration["AzureOpenAI:Endpoint"]
            ?? throw new InvalidOperationException("AzureOpenAI:Endpoint configuration is required.");
        _deploymentName = configuration["AzureOpenAI:DeploymentName"]
            ?? throw new InvalidOperationException("AzureOpenAI:DeploymentName configuration is required.");
        _apiKey = configuration["AzureOpenAI:ApiKey"]
            ?? throw new InvalidOperationException("AzureOpenAI:ApiKey configuration is required.");
        _logger = logger.ForContext<AzureOpenAISummarizer>();
    }

    /// <inheritdoc />
    public async Task<SummaryResult> SummarizeAsync(
        string extractedText, string? language = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(extractedText))
        {
            _logger.Warning("SummarizeAsync called with empty text, returning empty summary.");
            return new SummaryResult(
                Summary: string.Empty,
                Language: language ?? "en",
                KeyPoints: Array.Empty<string>());
        }

        // Truncate to approximately 8000 chars (~2000 tokens) to leave room for response
        var truncatedText = extractedText.Length > 8000
            ? extractedText[..8000]
            : extractedText;

        var resolvedLanguage = ResolveLanguage(language, truncatedText);
        var systemPrompt = BuildSummarizationSystemPrompt(resolvedLanguage);
        var userPrompt = BuildSummarizationUserPrompt(truncatedText);

        try
        {
            var response = await CallAzureOpenAIAsync(systemPrompt, userPrompt, ct);
            return ParseSummaryResponse(response, resolvedLanguage);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Azure OpenAI summarization failed for language '{Language}'", resolvedLanguage);

            return new SummaryResult(
                Summary: string.Empty,
                Language: resolvedLanguage,
                KeyPoints: Array.Empty<string>());
        }
    }

    /// <summary>
    /// Resolves the target language. If not specified, auto-detects from content.
    /// </summary>
    private static string ResolveLanguage(string? language, string text)
    {
        if (!string.IsNullOrWhiteSpace(language))
        {
            return language.ToLowerInvariant() switch
            {
                "en" or "english" => "English",
                "pa" or "punjabi" or "gurmukhi" => "Punjabi",
                "both" or "bilingual" => "Bilingual",
                _ => "English"
            };
        }

        // Auto-detect: check for Gurmukhi Unicode block (U+0A00–U+0A7F)
        var hasGurmukhi = text.Any(c => c >= '\u0A00' && c <= '\u0A7F');
        var hasLatin = text.Any(c => c >= 'A' && c <= 'z');

        return (hasGurmukhi, hasLatin) switch
        {
            (true, true) => "Bilingual",
            (true, false) => "Punjabi",
            _ => "English"
        };
    }

    private static string BuildSummarizationSystemPrompt(string language)
    {
        var languageInstruction = language switch
        {
            "Bilingual" => "Produce a bilingual summary: first in English, then in Punjabi (Gurmukhi script). Preserve key information from both language sections of the document.",
            "Punjabi" => "Produce the summary in Punjabi (Gurmukhi script).",
            _ => "Produce the summary in English."
        };

        return
            "You are an AI document summarizer for Municipal Corporation Ludhiana.\n" +
            "Your job is to create concise, informative summaries of government documents.\n\n" +
            $"{languageInstruction}\n\n" +
            "Respond ONLY with a valid JSON object in the following format:\n" +
            "{\n" +
            "  \"summary\": \"<concise summary of the document>\",\n" +
            "  \"keyPoints\": [\"<point1>\", \"<point2>\", \"<point3>\"],\n" +
            "  \"entities\": {\n" +
            "    \"names\": [\"<person/org names found>\"],\n" +
            "    \"dates\": [\"<important dates>\"],\n" +
            "    \"amounts\": [\"<monetary amounts>\"],\n" +
            "    \"properties\": [\"<property details if any>\"]\n" +
            "  }\n" +
            "}\n\n" +
            "Rules:\n" +
            "- Summary should be 2-4 sentences capturing the main purpose and key information\n" +
            "- Include 3-5 key points as bullet items\n" +
            "- Extract all named entities: people, organizations, dates, monetary amounts, property details\n" +
            "- For bilingual documents, the summary should cover content from both language sections\n" +
            "- Do not include any explanation or text outside the JSON object";
    }

    private static string BuildSummarizationUserPrompt(string text)
    {
        return $"Summarize the following government document:\n\n{text}";
    }

    private async Task<string> CallAzureOpenAIAsync(
        string systemPrompt, string userPrompt, CancellationToken ct)
    {
        var requestUrl = $"{_endpoint.TrimEnd('/')}/openai/deployments/{_deploymentName}/chat/completions?api-version=2024-02-01";

        var requestBody = new
        {
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            },
            temperature = 0.2,
            max_tokens = 1000,
            response_format = new { type = "json_object" }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUrl);
        request.Headers.Add("api-key", _apiKey);
        request.Content = JsonContent.Create(requestBody, options: JsonOptions);

        using var response = await _httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var responseBody = await response.Content.ReadFromJsonAsync<AzureOpenAIResponse>(JsonOptions, ct);
        var content = responseBody?.Choices?.FirstOrDefault()?.Message?.Content;

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new InvalidOperationException("Azure OpenAI returned an empty response.");
        }

        return content;
    }

    private SummaryResult ParseSummaryResponse(string jsonResponse, string language)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<SummaryJsonResponse>(jsonResponse, JsonOptions);

            if (parsed is null)
            {
                return new SummaryResult(string.Empty, language, Array.Empty<string>());
            }

            var summary = parsed.Summary ?? string.Empty;
            var keyPoints = parsed.KeyPoints ?? Array.Empty<string>();

            _logger.Information(
                "Document summarized in '{Language}' with {KeyPointCount} key points",
                language, keyPoints.Length);

            return new SummaryResult(summary, language, keyPoints);
        }
        catch (JsonException ex)
        {
            _logger.Warning(ex, "Failed to parse summary response: {Response}", jsonResponse);
            return new SummaryResult(string.Empty, language, Array.Empty<string>());
        }
    }

    #region Response Models

    private sealed class AzureOpenAIResponse
    {
        public List<Choice>? Choices { get; set; }
    }

    private sealed class Choice
    {
        public MessageContent? Message { get; set; }
    }

    private sealed class MessageContent
    {
        public string? Content { get; set; }
    }

    private sealed class SummaryJsonResponse
    {
        public string? Summary { get; set; }
        public string[]? KeyPoints { get; set; }
        public EntityInfo? Entities { get; set; }
    }

    private sealed class EntityInfo
    {
        public string[]? Names { get; set; }
        public string[]? Dates { get; set; }
        public string[]? Amounts { get; set; }
        public string[]? Properties { get; set; }
    }

    #endregion
}
