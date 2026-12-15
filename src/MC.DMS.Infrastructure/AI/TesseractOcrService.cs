using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Serilog;
using Tesseract;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// OCR service implementation using Tesseract 5 with English + Punjabi (Gurmukhi) LSTM models.
/// Falls back to Azure AI Document Intelligence REST API when confidence is below threshold.
/// Gracefully handles the case where Tesseract native binaries are unavailable.
/// </summary>
public sealed class TesseractOcrService : IOcrService, IDisposable
{
    private readonly ILogger _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _tessdataPath;
    private readonly decimal _confidenceThreshold;
    private readonly string? _azureEndpoint;
    private readonly string? _azureApiKey;
    private readonly bool _tesseractAvailable;

    private const string EnglishLang = "eng";
    private const string PunjabiLang = "pan";
    private const string CombinedLang = "eng+pan";

    public TesseractOcrService(
        IConfiguration configuration,
        IHttpClientFactory httpClientFactory,
        ILogger logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;

        _tessdataPath = configuration["Ocr:TessdataPath"]
            ?? Path.Combine(AppContext.BaseDirectory, "tessdata");
        _confidenceThreshold = decimal.TryParse(configuration["Ocr:ConfidenceThreshold"], out var threshold)
            ? threshold
            : 0.70m;
        _azureEndpoint = configuration["Ocr:Azure:Endpoint"];
        _azureApiKey = configuration["Ocr:Azure:ApiKey"];

        _tesseractAvailable = CheckTesseractAvailability();
    }

    /// <summary>
    /// Checks whether Tesseract native binaries and trained data are available.
    /// </summary>
    private bool CheckTesseractAvailability()
    {
        try
        {
            if (!Directory.Exists(_tessdataPath))
            {
                _logger.Warning(
                    "Tessdata directory not found at '{TessdataPath}'. Tesseract OCR will be unavailable; falling back to Azure AI Document Intelligence",
                    _tessdataPath);
                return false;
            }

            // Check for at least one trained data file
            var hasEngData = File.Exists(Path.Combine(_tessdataPath, "eng.traineddata"));
            var hasPanData = File.Exists(Path.Combine(_tessdataPath, "pan.traineddata"));

            if (!hasEngData && !hasPanData)
            {
                _logger.Warning(
                    "No trained LSTM models found in '{TessdataPath}'. Expected eng.traineddata and/or pan.traineddata",
                    _tessdataPath);
                return false;
            }

            // Verify Tesseract native library can load
            using var engine = new TesseractEngine(_tessdataPath, EnglishLang, EngineMode.LstmOnly);
            _logger.Information("Tesseract 5 OCR engine initialized successfully with LSTM mode");
            return true;
        }
        catch (Exception ex)
        {
            _logger.Warning(ex,
                "Tesseract native binaries not available. OCR will fall back to Azure AI Document Intelligence");
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<OcrResult> ExtractTextAsync(
        Stream fileStream, string filename, string? languageHint = null, CancellationToken ct = default)
    {
        if (_tesseractAvailable)
        {
            var result = await ExtractWithTesseractAsync(fileStream, filename, languageHint, ct);

            // Fall back to Azure if confidence is below threshold
            if (result.Confidence < _confidenceThreshold && IsAzureFallbackConfigured())
            {
                _logger.Information(
                    "Tesseract confidence {Confidence:P1} below threshold {Threshold:P1} for '{Filename}'. Falling back to Azure AI Document Intelligence",
                    result.Confidence, _confidenceThreshold, filename);

                fileStream.Position = 0;
                var azureResult = await ExtractWithAzureAsync(fileStream, filename, ct);
                if (azureResult is not null)
                {
                    return azureResult;
                }

                // If Azure also fails, return the Tesseract result anyway
                _logger.Warning("Azure AI fallback failed for '{Filename}'. Returning low-confidence Tesseract result", filename);
            }

            return result;
        }

        // Tesseract not available — use Azure directly
        if (IsAzureFallbackConfigured())
        {
            var azureResult = await ExtractWithAzureAsync(fileStream, filename, ct);
            if (azureResult is not null) return azureResult;
        }

        _logger.Error("No OCR engine available. Both Tesseract and Azure AI are unconfigured or unavailable");
        return new OcrResult(
            ExtractedText: string.Empty,
            DetectedLanguage: "unknown",
            Confidence: 0m,
            UsedFallback: false);
    }

    /// <inheritdoc />
    public async Task<BatchOcrResult> ProcessBatchAsync(
        IEnumerable<OcrBatchItem> items,
        IProgress<BatchOcrProgress>? progress = null,
        CancellationToken ct = default)
    {
        var itemList = items.ToList();
        var results = new List<BatchOcrItemResult>(itemList.Count);
        var stopwatch = Stopwatch.StartNew();
        var successCount = 0;
        var failureCount = 0;

        for (var i = 0; i < itemList.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var item = itemList[i];

            progress?.Report(new BatchOcrProgress(
                TotalItems: itemList.Count,
                CompletedItems: i,
                CurrentFilename: item.Filename,
                Status: BatchOcrItemStatus.Processing));

            try
            {
                var result = await ExtractTextAsync(item.FileStream, item.Filename, item.LanguageHint, ct);
                results.Add(new BatchOcrItemResult(item.Filename, result, ErrorMessage: null, IsSuccess: true));
                successCount++;

                progress?.Report(new BatchOcrProgress(
                    TotalItems: itemList.Count,
                    CompletedItems: i + 1,
                    CurrentFilename: item.Filename,
                    Status: BatchOcrItemStatus.Completed));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Batch OCR failed for '{Filename}'", item.Filename);
                results.Add(new BatchOcrItemResult(item.Filename, Result: null, ErrorMessage: ex.Message, IsSuccess: false));
                failureCount++;

                progress?.Report(new BatchOcrProgress(
                    TotalItems: itemList.Count,
                    CompletedItems: i + 1,
                    CurrentFilename: item.Filename,
                    Status: BatchOcrItemStatus.Failed));
            }
        }

        stopwatch.Stop();

        _logger.Information(
            "Batch OCR completed: {Total} files processed, {Success} succeeded, {Failed} failed in {Duration}",
            itemList.Count, successCount, failureCount, stopwatch.Elapsed);

        return new BatchOcrResult(
            Results: results,
            TotalProcessed: itemList.Count,
            SuccessCount: successCount,
            FailureCount: failureCount,
            TotalDuration: stopwatch.Elapsed);
    }

    /// <summary>
    /// Extracts text using Tesseract 5 with language detection.
    /// Uses LSTM-only mode for best accuracy on Gurmukhi script.
    /// </summary>
    private Task<OcrResult> ExtractWithTesseractAsync(
        Stream fileStream, string filename, string? languageHint, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();

            var language = ResolveLanguageCode(languageHint);

            using var engine = new TesseractEngine(_tessdataPath, language, EngineMode.LstmOnly);
            using var img = LoadPixFromStream(fileStream);
            using var page = engine.Process(img);

            var text = page.GetText();
            var confidence = (decimal)page.GetMeanConfidence();
            var detectedLang = DetectLanguageFromText(text, languageHint);

            _logger.Debug(
                "Tesseract extracted {CharCount} characters from '{Filename}' with confidence {Confidence:P1} (language: {Language})",
                text.Length, filename, confidence, detectedLang);

            return new OcrResult(
                ExtractedText: text.Trim(),
                DetectedLanguage: detectedLang,
                Confidence: confidence,
                UsedFallback: false);
        }, ct);
    }

    /// <summary>
    /// Falls back to Azure AI Document Intelligence REST API for text extraction.
    /// Uses the Read API (prebuilt-read model).
    /// </summary>
    private async Task<OcrResult?> ExtractWithAzureAsync(Stream fileStream, string filename, CancellationToken ct)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("AzureDocumentIntelligence");
            client.DefaultRequestHeaders.Add("Ocp-Apim-Subscription-Key", _azureApiKey);

            var analyzeUrl = $"{_azureEndpoint!.TrimEnd('/')}/documentintelligence/documentModels/prebuilt-read:analyze?api-version=2024-11-30";

            using var content = new StreamContent(fileStream);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
                GetContentType(filename));

            var response = await client.PostAsync(analyzeUrl, content, ct);
            response.EnsureSuccessStatusCode();

            // Get the operation-location header for polling
            var operationLocation = response.Headers.GetValues("Operation-Location").FirstOrDefault();
            if (string.IsNullOrEmpty(operationLocation))
            {
                _logger.Error("Azure AI Document Intelligence did not return Operation-Location header");
                return null;
            }

            // Poll for result
            return await PollAzureResultAsync(client, operationLocation, filename, ct);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Azure AI Document Intelligence failed for '{Filename}'", filename);
            return null;
        }
    }

    /// <summary>
    /// Polls the Azure AI Document Intelligence operation until completion.
    /// </summary>
    private async Task<OcrResult?> PollAzureResultAsync(
        HttpClient client, string operationUrl, string filename, CancellationToken ct)
    {
        const int maxAttempts = 30;
        const int delayMs = 2000;

        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(delayMs, ct);

            var response = await client.GetAsync(operationUrl, ct);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var status = root.GetProperty("status").GetString();

            if (status == "succeeded")
            {
                return ParseAzureResult(root, filename);
            }

            if (status == "failed")
            {
                _logger.Error("Azure AI Document Intelligence analysis failed for '{Filename}'", filename);
                return null;
            }
        }

        _logger.Warning("Azure AI Document Intelligence polling timed out for '{Filename}'", filename);
        return null;
    }

    /// <summary>
    /// Parses the Azure AI Document Intelligence result into an OcrResult.
    /// </summary>
    private OcrResult ParseAzureResult(JsonElement root, string filename)
    {
        var analyzeResult = root.GetProperty("analyzeResult");
        var content = analyzeResult.GetProperty("content").GetString() ?? string.Empty;

        // Extract detected languages
        var detectedLang = "eng";
        if (analyzeResult.TryGetProperty("languages", out var languages) && languages.GetArrayLength() > 0)
        {
            var primaryLang = languages[0].GetProperty("locale").GetString() ?? "en";
            detectedLang = primaryLang.StartsWith("pa") ? "Punjabi" : "English";
        }

        // Compute average confidence from pages
        var totalConfidence = 0.0m;
        var wordCount = 0;
        if (analyzeResult.TryGetProperty("pages", out var pages))
        {
            foreach (var page in pages.EnumerateArray())
            {
                if (page.TryGetProperty("words", out var words))
                {
                    foreach (var word in words.EnumerateArray())
                    {
                        if (word.TryGetProperty("confidence", out var conf))
                        {
                            totalConfidence += (decimal)conf.GetDouble();
                            wordCount++;
                        }
                    }
                }
            }
        }

        var avgConfidence = wordCount > 0 ? totalConfidence / wordCount : 0.85m;

        _logger.Information(
            "Azure AI extracted {CharCount} characters from '{Filename}' with confidence {Confidence:P1}",
            content.Length, filename, avgConfidence);

        return new OcrResult(
            ExtractedText: content.Trim(),
            DetectedLanguage: detectedLang,
            Confidence: avgConfidence,
            UsedFallback: true);
    }

    /// <summary>
    /// Loads a Pix image from a stream for Tesseract processing.
    /// </summary>
    private static Pix LoadPixFromStream(Stream stream)
    {
        // Read into byte array since Pix requires seekable access
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return Pix.LoadFromMemory(ms.ToArray());
    }

    /// <summary>
    /// Resolves the Tesseract language code from a hint string.
    /// For mixed or unknown documents, uses combined English+Punjabi.
    /// </summary>
    private static string ResolveLanguageCode(string? languageHint)
    {
        if (string.IsNullOrWhiteSpace(languageHint))
            return CombinedLang;

        return languageHint.ToLowerInvariant() switch
        {
            "english" or "eng" or "en" => EnglishLang,
            "punjabi" or "pan" or "pa" or "gurmukhi" => PunjabiLang,
            _ => CombinedLang
        };
    }

    /// <summary>
    /// Detects the predominant language from extracted text using Unicode range analysis.
    /// Gurmukhi script: U+0A00–U+0A7F
    /// </summary>
    private static string DetectLanguageFromText(string text, string? hint)
    {
        if (string.IsNullOrWhiteSpace(text))
            return hint ?? "English";

        var gurmukhiCount = 0;
        var latinCount = 0;

        foreach (var ch in text)
        {
            if (ch >= '\u0A00' && ch <= '\u0A7F')
                gurmukhiCount++;
            else if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))
                latinCount++;
        }

        if (gurmukhiCount == 0 && latinCount == 0)
            return hint ?? "English";

        var total = gurmukhiCount + latinCount;
        var gurmukhiRatio = (double)gurmukhiCount / total;

        return gurmukhiRatio switch
        {
            > 0.7 => "Punjabi",
            < 0.3 => "English",
            _ => "Mixed"
        };
    }

    /// <summary>
    /// Determines content type from filename extension for Azure API calls.
    /// </summary>
    private static string GetContentType(string filename)
    {
        var ext = Path.GetExtension(filename).ToLowerInvariant();
        return ext switch
        {
            ".pdf" => "application/pdf",
            ".tiff" or ".tif" => "image/tiff",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".bmp" => "image/bmp",
            _ => "application/octet-stream"
        };
    }

    private bool IsAzureFallbackConfigured()
        => !string.IsNullOrWhiteSpace(_azureEndpoint) && !string.IsNullOrWhiteSpace(_azureApiKey);

    public void Dispose()
    {
        // TesseractEngine instances are created per-call, so no cleanup needed at service level.
    }
}
