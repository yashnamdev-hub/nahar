using System.Net.Http.Json;
using System.Text.Json.Serialization;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// Strong-typed client that calls the Python PaddleOCR + Tesseract hybrid sidecar microservice.
/// </summary>
public sealed class PythonPaddleOcrClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<PythonPaddleOcrClient> _logger;
    private readonly bool _enabled;

    public PythonPaddleOcrClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<PythonPaddleOcrClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _enabled = configuration.GetValue<bool>("PythonOcr:Enabled", true);

        var baseUrl = configuration["PythonOcr:BaseUrl"] ?? "http://127.0.0.1:8500";
        _httpClient.BaseAddress = new Uri(baseUrl);

        var timeoutSec = configuration.GetValue<int>("PythonOcr:TimeoutSeconds", 60);
        _httpClient.Timeout = TimeSpan.FromSeconds(timeoutSec);
    }

    public bool IsEnabled => _enabled;

    public async Task<PythonOcrResponseDto?> PerformOcrAsync(
        byte[] imageBytes, string filename, string languageHint = "mixed",
        CancellationToken ct = default)
    {
        if (!_enabled)
            return null;

        try
        {
            using var content = new MultipartFormDataContent();
            var fileContent = new ByteArrayContent(imageBytes);
            var mediaType = filename.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                ? "application/pdf"
                : "image/jpeg";
            fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
            content.Add(fileContent, "file", filename);
            content.Add(new StringContent(languageHint), "language_hint");

            _logger.LogInformation("Sending {Filename} ({SizeKB:F1} KB) to Python PaddleOCR sidecar at {BaseUrl}...",
                filename, imageBytes.Length / 1024.0, _httpClient.BaseAddress);

            var response = await _httpClient.PostAsync("/ocr", content, ct);
            if (!response.IsSuccessStatusCode)
            {
                var errorMsg = await response.Content.ReadAsStringAsync(ct);
                _logger.LogWarning("Python PaddleOCR sidecar returned HTTP {StatusCode}: {ErrorBody}",
                    (int)response.StatusCode, errorMsg);
                return null;
            }

            var result = await response.Content.ReadFromJsonAsync<PythonOcrResponseDto>(cancellationToken: ct);
            if (result != null)
            {
                _logger.LogInformation(
                    "Python PaddleOCR sidecar completed for {Filename}: Extracted {Count} regions ({Chars} chars), {Confidence:P1} confidence, Lang: '{Lang}' in {Duration}ms",
                    filename, result.TextRegions?.Count ?? 0, result.ExtractedText.Length,
                    result.OcrConfidence, result.OcrLanguage, result.DurationMs);
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Python PaddleOCR sidecar request failed for {Filename}. Will fall back to Tesseract.", filename);
            return null;
        }
    }
}

public sealed record PythonOcrResponseDto(
    [property: JsonPropertyName("extractedText")] string ExtractedText,
    [property: JsonPropertyName("ocrLanguage")] string OcrLanguage,
    [property: JsonPropertyName("ocrConfidence")] double OcrConfidence,
    [property: JsonPropertyName("regionCount")] int RegionCount,
    [property: JsonPropertyName("engineUsed")] string EngineUsed,
    [property: JsonPropertyName("durationMs")] int DurationMs,
    [property: JsonPropertyName("isHandwritten")] bool IsHandwritten,
    [property: JsonPropertyName("textRegions")] IReadOnlyList<PythonTextRegionDto>? TextRegions);

public sealed record PythonTextRegionDto(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("confidence")] double Confidence,
    [property: JsonPropertyName("boundingBox")] PythonBoundingBoxDto? BoundingBox,
    [property: JsonPropertyName("isHandwritten")] bool IsHandwritten,
    [property: JsonPropertyName("engine")] string Engine);

public sealed record PythonBoundingBoxDto(
    [property: JsonPropertyName("x")] int X,
    [property: JsonPropertyName("y")] int Y,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height);
