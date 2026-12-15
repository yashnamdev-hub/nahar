using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// Azure OpenAI-powered document classifier.
/// Confidence thresholds: >85% auto-assign, 50-85% suggest top-3, below 50% flag manual.
/// </summary>
public sealed class AzureOpenAIClassifier : IDocumentClassifier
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

    /// <summary>
    /// Categories available for classification (matches seeded database categories).
    /// </summary>
    private static readonly string[] AvailableCategories =
    [
        "Birth Certificate",
        "Death Certificate",
        "Land Records",
        "Tax Records",
        "Building Plans",
        "Council Minutes",
        "Correspondence",
        "Financial Records"
    ];

    public AzureOpenAIClassifier(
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
        _logger = logger.ForContext<AzureOpenAIClassifier>();
    }

    /// <inheritdoc />
    public async Task<ClassificationResult> ClassifyAsync(
        string extractedText, byte[] imageBytes, string? filename = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(extractedText))
        {
            _logger.Warning("ClassifyAsync called with empty text, returning low-confidence result.");
            return new ClassificationResult(
                Category: "Unknown",
                DocumentType: "Unknown",
                Language: "Unknown",
                Confidence: 0m,
                Summary: "",
                Fields: new Dictionary<string, string>(),
                Keywords: Array.Empty<string>());
        }

        // Truncate text to avoid exceeding token limits (approx 4000 chars ~ 1000 tokens)
        var truncatedText = extractedText.Length > 4000
            ? extractedText[..4000]
            : extractedText;

        var systemPrompt = BuildClassificationSystemPrompt();
        var userPrompt = BuildClassificationUserPrompt(truncatedText, filename);

        try
        {
            var response = await CallAzureOpenAIAsync(systemPrompt, userPrompt, ct);
            return ParseClassificationResponse(response);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Azure OpenAI classification failed for document {Filename}", filename);

            // Return low-confidence result on failure so document gets flagged for manual classification
            return new ClassificationResult(
                Category: "Unknown",
                DocumentType: "Unknown",
                Language: "Unknown",
                Confidence: 0m,
                Summary: "",
                Fields: new Dictionary<string, string>(),
                Keywords: Array.Empty<string>());
        }
    }

    private static string BuildClassificationSystemPrompt()
    {
        var categories = string.Join(", ", AvailableCategories.Select(c => $"\"{c}\""));

        return
            "You are an AI document classifier for Municipal Corporation Ludhiana.\n" +
            $"Your job is to classify government documents into one of the following categories: [{categories}].\n\n" +
            "Respond ONLY with a valid JSON object in the following format:\n" +
            "{\n" +
            "  \"classification\": \"<category name>\",\n" +
            "  \"confidence\": <number between 0 and 100>,\n" +
            "  \"suggestedTags\": [\"<tag1>\", \"<tag2>\", \"<tag3>\"],\n" +
            "  \"alternativeCategories\": [\n" +
            "    {\"category\": \"<name>\", \"confidence\": <number>},\n" +
            "    {\"category\": \"<name>\", \"confidence\": <number>}\n" +
            "  ]\n" +
            "}\n\n" +
            "Rules:\n" +
            "- confidence is a percentage (0-100) indicating how sure you are\n" +
            "- suggestedTags should be 2-5 relevant keywords from the document\n" +
            "- alternativeCategories should list the next 2 most likely categories\n" +
            "- If the document is in Punjabi (Gurmukhi), classify based on content meaning\n" +
            "- Do not include any explanation or text outside the JSON object";
    }

    private static string BuildClassificationUserPrompt(string text, string? filename)
    {
        var filenameHint = !string.IsNullOrWhiteSpace(filename)
            ? $"\nFilename: {filename}"
            : string.Empty;

        return $"Classify the following document:{filenameHint}\n\nDocument content:\n{text}";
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
            temperature = 0.1,
            max_tokens = 500,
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

    private ClassificationResult ParseClassificationResponse(string jsonResponse)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<ClassificationJsonResponse>(jsonResponse, JsonOptions);

            if (parsed is null)
            {
                return new ClassificationResult(
                    Category: "Unknown",
                    DocumentType: "Unknown",
                    Language: "Unknown",
                    Confidence: 0m,
                    Summary: "",
                    Fields: new Dictionary<string, string>(),
                    Keywords: Array.Empty<string>());
            }

            var classification = parsed.Classification ?? "Unknown";
            var confidence = Math.Clamp(parsed.Confidence, 0m, 100m);
            var tags = parsed.SuggestedTags ?? Array.Empty<string>();

            _logger.Information(
                "Document classified as '{Classification}' with confidence {Confidence}%",
                classification, confidence);

            return new ClassificationResult(
                Category: classification,
                DocumentType: classification,
                Language: "Unknown",
                Confidence: confidence,
                Summary: "",
                Fields: new Dictionary<string, string>(),
                Keywords: tags);
        }
        catch (JsonException ex)
        {
            _logger.Warning(ex, "Failed to parse classification response: {Response}", jsonResponse);
            return new ClassificationResult(
                Category: "Unknown",
                DocumentType: "Unknown",
                Language: "Unknown",
                Confidence: 0m,
                Summary: "",
                Fields: new Dictionary<string, string>(),
                Keywords: Array.Empty<string>());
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

    private sealed class ClassificationJsonResponse
    {
        public string? Classification { get; set; }
        public decimal Confidence { get; set; }

        [JsonPropertyName("suggestedTags")]
        public string[]? SuggestedTags { get; set; }

        [JsonPropertyName("alternativeCategories")]
        public AlternativeCategory[]? AlternativeCategories { get; set; }
    }

    private sealed class AlternativeCategory
    {
        public string? Category { get; set; }
        public decimal Confidence { get; set; }
    }

    #endregion
}
