using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MC.DMS.Domain.Entities;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// Specialized metadata extraction engine using Google Gemini.
/// Queries dynamic category metadata definitions from [master].[DocumentCategoryMetadata]
/// and prompts Gemini with the target field schema to perform precise, document-type-specific extraction.
/// </summary>
public sealed class GeminiDocumentMetadataExtractor : IDocumentMetadataExtractor
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly IConfiguration _configuration;
    private readonly IDocumentRepository _documentRepository;
    private readonly IDocumentStorageService _storageService;
    private readonly IDocumentMetadataRepository _metadataRepository;
    private readonly IOcrProcessingService _ocrProcessingService;
    private readonly ILogger<GeminiDocumentMetadataExtractor> _logger;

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

    public GeminiDocumentMetadataExtractor(
        HttpClient httpClient,
        IConfiguration configuration,
        IDocumentRepository documentRepository,
        IDocumentStorageService storageService,
        IDocumentMetadataRepository metadataRepository,
        IOcrProcessingService ocrProcessingService,
        ILogger<GeminiDocumentMetadataExtractor> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _apiKey = configuration["Gemini:ApiKey"]
            ?? throw new InvalidOperationException("Gemini:ApiKey configuration is required.");
        _documentRepository = documentRepository;
        _storageService = storageService;
        _metadataRepository = metadataRepository;
        _ocrProcessingService = ocrProcessingService;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<DocumentMetadataExtractionResult> ExtractMetadataAsync(
        int documentId,
        int? categoryId = null,
        CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
        {
            throw new KeyNotFoundException($"Document with ID {documentId} was not found.");
        }

        var effectiveCategoryId = categoryId ?? (int)document.CategoryId;

        // 1. Fetch dynamic metadata fields configured for this category
        var schemaFields = await _metadataRepository.GetDefinitionAsync(documentId, effectiveCategoryId, ct);
        if (schemaFields.Count == 0)
        {
            _logger.LogInformation("No category metadata fields defined for Category ID {CategoryId}. Returning empty result.", effectiveCategoryId);
            return new DocumentMetadataExtractionResult(
                DocumentId: documentId,
                CategoryId: effectiveCategoryId,
                CategoryName: null,
                OverallConfidence: 0m,
                Fields: Array.Empty<ExtractedMetadataField>(),
                Summary: "No dynamic metadata fields mapped to this category.");
        }

        // 2. Obtain OCR text and file sample safely
        var extractedText = document.ExtractedText;
        byte[]? fileBytes = null;
        const long MaxInlineSizeBytes = 15 * 1024 * 1024; // 15 MB limit for Gemini REST inlineData

        var hasExistingOcr = !string.IsNullOrWhiteSpace(extractedText);
        var isLargeDocument = document.FileSizeBytes > MaxInlineSizeBytes;

        // If we don't have OCR text yet, or the file is small enough to pass visual inlineData to Gemini:
        if (!hasExistingOcr || !isLargeDocument)
        {
            try
            {
                await using var stream = await _storageService.DownloadAsync(document.StorageKey, ct);
                if (isLargeDocument)
                {
                    // For large documents (up to 2 GB), only read up to 15 MB to extract OCR text / first page
                    using var ms = new MemoryStream();
                    var buffer = new byte[81920];
                    long totalRead = 0;
                    while (totalRead < MaxInlineSizeBytes)
                    {
                        var bytesToRead = (int)Math.Min(buffer.Length, MaxInlineSizeBytes - totalRead);
                        var read = await stream.ReadAsync(buffer.AsMemory(0, bytesToRead), ct);
                        if (read == 0) break;
                        await ms.WriteAsync(buffer.AsMemory(0, read), ct);
                        totalRead += read;
                    }
                    fileBytes = ms.ToArray();
                }
                else
                {
                    using var ms = new MemoryStream();
                    await stream.CopyToAsync(ms, ct);
                    fileBytes = ms.ToArray();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not download document file for ID {DocumentId}. Will rely on OCR text if present.", documentId);
            }
        }

        // 3. Ensure OCR text is available
        if (string.IsNullOrWhiteSpace(extractedText) && fileBytes is not null && fileBytes.Length > 0)
        {
            try
            {
                using var ocrStream = new MemoryStream(fileBytes);
                var ocrResult = await _ocrProcessingService.PerformOcrAsync(documentId, ocrStream, "mixed", ct);
                extractedText = ocrResult.ExtractedText;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to run on-demand OCR for Document ID {DocumentId}. Proceeding with prompt only.", documentId);
            }
        }

        // 4. Construct category field schema for Gemini prompt
        var fieldsSchemaText = string.Join("\n", schemaFields.Select(f =>
            $"- FieldId: {f.MetadataFieldId}, FieldName: \"{f.FieldName}\", Label: \"{f.FieldLabel}\", DataType: \"{f.DataType}\"" +
            (string.IsNullOrWhiteSpace(f.ValidationRegex) ? "" : $", FormatRegex: \"{f.ValidationRegex}\"") +
            (f.IsRequired ? " (MANDATORY)" : "")));

        var prompt = $@"You are a specialized Municipal Corporation document metadata extraction engine.
You are given a municipal scanned document image and its OCR text layer.
The document belongs to Category ID: {effectiveCategoryId}.

Your mission is to extract ONLY the specific target fields listed below.

TARGET FIELDS SCHEMA:
{fieldsSchemaText}

EXTRACTION RULES:
1. Inspect both the scanned visual document image and the OCR text.
2. For each field in the schema, extract the accurate value found in the document.
3. Clean and standardize the value:
   - For dates: use standard readable format (YYYY-MM-DD or DD/MM/YYYY).
   - For amounts/numbers: extract digits cleanly.
   - For names: extract proper individual/organization names.
4. If a field is NOT present in the document, return null for that field's value. Do NOT hallucinate or guess.
5. Provide a realistic confidence score (0.0 to 100.0) for each extracted field based on OCR legibility.

Return ONLY a valid JSON object matching this schema without any markdown wrapping:
{{
  ""overallConfidence"": (number 0.0 to 100.0),
  ""summary"": ""(brief 1-sentence document description)"",
  ""extractedFields"": [
    {{
      ""fieldId"": (integer matching FieldId from schema),
      ""fieldName"": ""(exact FieldName)"",
      ""value"": ""(extracted text value or null)"",
      ""confidence"": (number 0.0 to 100.0)
    }}
  ]
}}";

        // 5. Build Gemini API multimodal payload
        var partsList = new List<object>
        {
            new { text = prompt },
            new { text = $"Extracted OCR Text:\n{extractedText ?? string.Empty}" }
        };

        // Only attach inline visual data if the file is within Gemini's 20 MB API request limit
        if (fileBytes is not null && fileBytes.Length > 0 && fileBytes.Length <= MaxInlineSizeBytes)
        {
            var mimeType = ResolveMimeType(document.Filename, document.MimeType);
            var base64Data = Convert.ToBase64String(fileBytes);
            partsList.Add(new
            {
                inlineData = new
                {
                    mimeType = mimeType,
                    data = base64Data
                }
            });
        }

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = partsList.ToArray()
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
                _logger.LogWarning("Gemini ({Model}) returned HTTP {StatusCode} for document {DocId}: {Error}",
                    modelName, resp.StatusCode, documentId, err);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Gemini ({Model}) call failed for document {DocId}", modelName, documentId);
            }
        }

        if (string.IsNullOrWhiteSpace(responseJson))
        {
            _logger.LogError("All Gemini model endpoints failed for document {DocId}. Returning schema fallback.", documentId);
            return FallbackFromSchema(documentId, effectiveCategoryId, schemaFields);
        }

        try
        {
            var geminiResponse = JsonSerializer.Deserialize<GeminiResponse>(responseJson, JsonOptions);
            var jsonText = geminiResponse?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;

            if (string.IsNullOrWhiteSpace(jsonText))
            {
                _logger.LogWarning("Gemini ({Model}) returned empty text for document {DocId}", successfulModel, documentId);
                return FallbackFromSchema(documentId, effectiveCategoryId, schemaFields);
            }

            jsonText = CleanJsonString(jsonText);

            var parsed = JsonSerializer.Deserialize<GeminiExtractionJsonDto>(jsonText, JsonOptions);
            if (parsed == null || parsed.ExtractedFields == null)
            {
                return FallbackFromSchema(documentId, effectiveCategoryId, schemaFields);
            }

            // Map and correlate with schema definitions to guarantee exact FieldId & FieldLabels
            var resultFields = new List<ExtractedMetadataField>();
            foreach (var schemaField in schemaFields)
            {
                var match = parsed.ExtractedFields.FirstOrDefault(ef =>
                    ef.FieldId == schemaField.MetadataFieldId ||
                    string.Equals(ef.FieldName, schemaField.FieldName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ef.FieldName, schemaField.FieldLabel, StringComparison.OrdinalIgnoreCase));

                var extractedValue = match?.Value?.Trim();
                var confidence = match != null ? (decimal)match.Confidence : 0m;

                resultFields.Add(new ExtractedMetadataField(
                    FieldId: schemaField.MetadataFieldId,
                    FieldName: schemaField.FieldName,
                    FieldLabel: schemaField.FieldLabel,
                    Value: string.IsNullOrWhiteSpace(extractedValue) ? null : extractedValue,
                    Confidence: confidence));
            }

            _logger.LogInformation(
                "Gemini metadata extraction succeeded for Document ID {DocId}: {FieldCount} fields extracted with {Confidence:F1}% overall confidence.",
                documentId, resultFields.Count(f => !string.IsNullOrEmpty(f.Value)), parsed.OverallConfidence);

            return new DocumentMetadataExtractionResult(
                DocumentId: documentId,
                CategoryId: effectiveCategoryId,
                CategoryName: null,
                OverallConfidence: (decimal)parsed.OverallConfidence,
                Fields: resultFields,
                Summary: parsed.Summary);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception during Gemini metadata extraction for document {DocId}", documentId);
            return FallbackFromSchema(documentId, effectiveCategoryId, schemaFields);
        }
    }

    /// <inheritdoc/>
    public async Task<DocumentMetadataExtractionResult> ExtractAndPersistMetadataAsync(
        int documentId,
        int userId,
        int? categoryId = null,
        CancellationToken ct = default)
    {
        var extraction = await ExtractMetadataAsync(documentId, categoryId, ct);

        // Filter populated fields and convert to DTOs for persistence
        var valueDtos = extraction.Fields
            .Where(f => !string.IsNullOrWhiteSpace(f.Value))
            .Select(f => new DocumentMetadataValueDto
            {
                FieldId = f.FieldId,
                Value = f.Value
            })
            .ToList();

        if (valueDtos.Count > 0)
        {
            await _metadataRepository.SaveValuesAsync(documentId, userId, valueDtos, ct);
            _logger.LogInformation("Persisted {Count} extracted metadata fields for Document ID {DocId}.",
                valueDtos.Count, documentId);
        }

        return extraction;
    }

    private static string ResolveMimeType(string filename, string? mimeType)
    {
        if (!string.IsNullOrWhiteSpace(mimeType) && !mimeType.Contains("octet-stream", StringComparison.OrdinalIgnoreCase))
        {
            return mimeType;
        }

        var ext = Path.GetExtension(filename).ToLowerInvariant();
        return ext switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
    }

    private static DocumentMetadataExtractionResult FallbackFromSchema(
        int documentId,
        int categoryId,
        IReadOnlyList<DocumentMetadataFieldRecord> schemaFields)
    {
        var fields = schemaFields.Select(f => new ExtractedMetadataField(
            FieldId: f.MetadataFieldId,
            FieldName: f.FieldName,
            FieldLabel: f.FieldLabel,
            Value: f.CurrentValue,
            Confidence: 0m
        )).ToList();

        return new DocumentMetadataExtractionResult(
            DocumentId: documentId,
            CategoryId: categoryId,
            CategoryName: null,
            OverallConfidence: 0m,
            Fields: fields,
            Summary: "Extraction fallback - values unchanged.");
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

    #region Gemini JSON Models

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

    private sealed class GeminiExtractionJsonDto
    {
        public double OverallConfidence { get; set; }
        public string? Summary { get; set; }
        public List<GeminiFieldDto>? ExtractedFields { get; set; }
    }

    private sealed class GeminiFieldDto
    {
        public int FieldId { get; set; }
        public string? FieldName { get; set; }
        public string? Value { get; set; }
        public double Confidence { get; set; }
    }

    #endregion
}
