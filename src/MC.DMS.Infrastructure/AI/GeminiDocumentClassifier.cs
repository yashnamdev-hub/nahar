using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// Google Gemini implementation of IDocumentClassifier.
/// Uses a multimodal approach (Image + OCR Text) to return structured JSON.
/// </summary>
public sealed class GeminiDocumentClassifier : IDocumentClassifier
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly IConfiguration _configuration;
    private readonly ILogger _logger;

    private static readonly string[] FallbackModels =
    [
        "gemini-3.5-flash-lite",
        "gemini-3.5-flash",
        "gemini-flash-lite-latest",
        "gemini-3-flash-preview"
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public GeminiDocumentClassifier(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _apiKey = configuration["Gemini:ApiKey"]
            ?? throw new InvalidOperationException("Gemini:ApiKey configuration is required.");
        _logger = logger.ForContext<GeminiDocumentClassifier>();
    }

    public async Task<ClassificationResult> ClassifyAsync(string extractedText, byte[] imageBytes, string? filename = null, CancellationToken ct = default)
    {
        var prompt = @"Analyze this document image and its extracted OCR text. 
Return ONLY a valid JSON object matching this schema without any markdown formatting:
{
  ""category"": ""(Birth Certificate, Death Certificate, Land Records, Tax Records, Building Plans, Council Minutes, Correspondence, Financial Records)"",
  ""documentType"": ""(Specific type like Sale Deed, Receipt, etc.)"",
  ""language"": ""(English, Punjabi, Hindi, or Mixed)"",
  ""confidence"": (number 0.0 to 100.0),
  ""summary"": ""(Brief 1-sentence summary)"",
  ""fields"": { ""Key"": ""Value"" },
  ""keywords"": [""tag1"", ""tag2""]
}";

        var base64Image = Convert.ToBase64String(imageBytes);
        var mimeType = ResolveMimeType(filename, imageBytes);

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new { text = "Extracted OCR Text:\n" + extractedText },
                        new
                        {
                            inlineData = new
                            {
                                mimeType = mimeType,
                                data = base64Image
                            }
                        }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.1,
                responseMimeType = "application/json"
            }
        };

        var configuredModel = _configuration["Gemini:Model"];
        var modelsToTry = new List<string>();
        if (!string.IsNullOrWhiteSpace(configuredModel))
        {
            modelsToTry.Add(configuredModel);
        }
        foreach (var m in FallbackModels)
        {
            if (!modelsToTry.Contains(m, StringComparer.OrdinalIgnoreCase))
            {
                modelsToTry.Add(m);
            }
        }

        string? successfulModel = null;
        string? responseJson = null;

        foreach (var modelName in modelsToTry)
        {
            var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{modelName}:generateContent?key={_apiKey}";
            try
            {
                var resp = await _httpClient.PostAsJsonAsync(endpoint, payload, JsonOptions, ct);
                if (resp.IsSuccessStatusCode)
                {
                    successfulModel = modelName;
                    responseJson = await resp.Content.ReadAsStringAsync(ct);
                    break;
                }

                var err = await resp.Content.ReadAsStringAsync(ct);
                _logger.Warning("Gemini ({Model}) returned HTTP {StatusCode} during classification of {Filename}: {Error}",
                    modelName, resp.StatusCode, filename, err);
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Gemini ({Model}) call failed during classification of {Filename}", modelName, filename);
            }
        }

        if (string.IsNullOrWhiteSpace(responseJson))
        {
            _logger.Warning("All Gemini endpoints failed for classification of {Filename}. Returning fallback.", filename);
            return GetFallbackResult();
        }

        try
        {
            var geminiResponse = JsonSerializer.Deserialize<GeminiResponse>(responseJson, JsonOptions);
            var jsonContent = geminiResponse?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;

            if (string.IsNullOrWhiteSpace(jsonContent))
            {
                _logger.Warning("Gemini ({Model}) returned empty JSON for classification of {Filename}.", successfulModel, filename);
                return GetFallbackResult();
            }

            jsonContent = CleanJsonString(jsonContent);

            var result = JsonSerializer.Deserialize<GeminiParsedResult>(jsonContent, JsonOptions);
            if (result == null)
            {
                return GetFallbackResult();
            }

            _logger.Information("Gemini ({Model}) successfully classified document {Filename} as {Category} ({Confidence}%)",
                successfulModel, filename, result.Category, result.Confidence);

            return new ClassificationResult(
                Category: result.Category ?? "Unknown",
                DocumentType: result.DocumentType ?? "Unknown",
                Language: result.Language ?? "Unknown",
                Confidence: result.Confidence,
                Summary: result.Summary ?? string.Empty,
                Fields: result.Fields ?? new Dictionary<string, string>(),
                Keywords: result.Keywords ?? Array.Empty<string>());
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to parse Gemini classification JSON for {Filename}", filename);
            return GetFallbackResult();
        }
    }

    private static string ResolveMimeType(string? filename, byte[] bytes)
    {
        if (bytes.Length > 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46)
        {
            return "application/pdf";
        }
        if (filename?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "application/pdf";
        }
        if (filename?.EndsWith(".png", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "image/png";
        }
        if (filename?.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "image/webp";
        }
        return "image/jpeg";
    }

    private static string CleanJsonString(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed.Substring(7);
        }
        else if (trimmed.StartsWith("```"))
        {
            trimmed = trimmed.Substring(3);
        }

        if (trimmed.EndsWith("```"))
        {
            trimmed = trimmed.Substring(0, trimmed.Length - 3);
        }

        return trimmed.Trim();
    }

    private static ClassificationResult GetFallbackResult()
    {
        return new ClassificationResult(
            Category: "Unknown",
            DocumentType: "Unknown",
            Language: "Unknown",
            Confidence: 0m,
            Summary: "Failed to classify",
            Fields: new Dictionary<string, string>(),
            Keywords: Array.Empty<string>());
    }

    #region Gemini Response Models

    private sealed class GeminiResponse
    {
        public List<Candidate>? Candidates { get; set; }
    }

    private sealed class Candidate
    {
        public Content? Content { get; set; }
    }

    private sealed class Content
    {
        public List<Part>? Parts { get; set; }
    }

    private sealed class Part
    {
        public string? Text { get; set; }
    }

    private sealed class GeminiParsedResult
    {
        public string? Category { get; set; }
        public string? DocumentType { get; set; }
        public string? Language { get; set; }
        public decimal Confidence { get; set; }
        public string? Summary { get; set; }
        public Dictionary<string, string>? Fields { get; set; }
        public string[]? Keywords { get; set; }
    }

    #endregion
}
