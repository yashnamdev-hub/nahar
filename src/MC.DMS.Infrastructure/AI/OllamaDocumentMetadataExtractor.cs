using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MC.DMS.Domain.Entities;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// On-premise, 100% private and free metadata extraction engine powered by Qwen 2.5 via local Ollama.
/// Does not call external cloud APIs. Queries dynamic category metadata definitions from
/// [master].[DocumentCategoryMetadata] and prompts Qwen 2.5 with strict JSON schema constraints.
/// </summary>
public sealed class OllamaDocumentMetadataExtractor : IDocumentMetadataExtractor
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly IDocumentRepository _documentRepository;
    private readonly IDocumentStorageService _storageService;
    private readonly IDocumentMetadataRepository _metadataRepository;
    private readonly IOcrProcessingService _ocrProcessingService;
    private readonly IEncryptionService? _encryptionService;
    private readonly IOcrResultRepository? _ocrResultRepository;
    private readonly ILogger<OllamaDocumentMetadataExtractor> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public OllamaDocumentMetadataExtractor(
        HttpClient httpClient,
        IConfiguration configuration,
        IDocumentRepository documentRepository,
        IDocumentStorageService storageService,
        IDocumentMetadataRepository metadataRepository,
        IOcrProcessingService ocrProcessingService,
        ILogger<OllamaDocumentMetadataExtractor> logger,
        IEncryptionService? encryptionService = null,
        IOcrResultRepository? ocrResultRepository = null)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _documentRepository = documentRepository;
        _storageService = storageService;
        _metadataRepository = metadataRepository;
        _ocrProcessingService = ocrProcessingService;
        _logger = logger;
        _encryptionService = encryptionService;
        _ocrResultRepository = ocrResultRepository;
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

        // 2. Ensure OCR text is available
        var extractedText = document.ExtractedText;
        if (string.IsNullOrWhiteSpace(extractedText))
        {
            try
            {
                await using var rawStream = await _storageService.DownloadAsync(document.StorageKey, ct);
                Stream plainStream = rawStream;

                // Files at rest are AES-encrypted; decrypt before OCR / PDF parsing
                if (_encryptionService is not null && !string.IsNullOrWhiteSpace(document.EncryptionKeyId))
                {
                    _logger.LogInformation("Decrypting document {DocumentId} with key '{KeyId}' before OCR...", documentId, document.EncryptionKeyId);
                    plainStream = await _encryptionService.DecryptAsync(rawStream, document.EncryptionKeyId, ct);
                }

                using var memoryStream = new MemoryStream();
                await plainStream.CopyToAsync(memoryStream, ct);
                memoryStream.Position = 0;

                var ocrResult = await _ocrProcessingService.PerformOcrAsync(documentId, memoryStream, "mixed", ct);
                extractedText = ocrResult.ExtractedText;

                // Persist extracted text so future metadata extractions avoid re-running OCR
                if (!string.IsNullOrWhiteSpace(extractedText) && _ocrResultRepository is not null)
                {
                    try
                    {
                        await _ocrResultRepository.SaveOcrResultAsync(documentId, ocrResult, ct);
                        _logger.LogInformation("Saved extracted OCR text ({Length} chars) to database for Document ID {DocumentId}.", extractedText.Length, documentId);
                    }
                    catch (Exception saveEx)
                    {
                        _logger.LogWarning(saveEx, "Could not persist extracted OCR text for Document ID {DocumentId}.", documentId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to run on-demand OCR for Document ID {DocumentId}. Proceeding with available text.", documentId);
            }
        }

        // 3. Construct category field schema for Qwen prompt
        var fieldsSchemaText = string.Join("\n", schemaFields.Select(f =>
            $"- FieldId: {f.MetadataFieldId}, FieldName: \"{f.FieldName}\", Label: \"{f.FieldLabel}\", DataType: \"{f.DataType}\"" +
            (string.IsNullOrWhiteSpace(f.ValidationRegex) ? "" : $", FormatRegex: \"{f.ValidationRegex}\"") +
            (f.IsRequired ? " (MANDATORY)" : "")));

        var systemPrompt = @"You are a specialized Municipal Corporation document metadata extraction engine.
Your task is to extract ONLY the specific target fields requested according to the schema provided.
Rules:
1. Extract accurate values found in the document text (including English, Hindi, and Punjabi/Gurmukhi).
2. Clean and standardize:
   - Dates: YYYY-MM-DD or DD/MM/YYYY.
   - Numbers/Amounts: extract clean digits/amounts.
   - Names: extract proper individual/organization names.
3. If a field is NOT present in the text, return null for that field's value. Do NOT hallucinate.
4. Provide a confidence score (0.0 to 100.0) for each field.
5. Return strictly valid JSON matching this schema:
{
  ""overallConfidence"": 90.0,
  ""summary"": ""brief 1-sentence document summary"",
  ""extractedFields"": [
    {
      ""fieldId"": 1,
      ""fieldName"": ""exact field name"",
      ""value"": ""extracted value or null"",
      ""confidence"": 95.0
    }
  ]
}";

        var textSample = string.IsNullOrWhiteSpace(extractedText)
            ? "No OCR text extracted from document."
            : (extractedText.Length > 10000 ? extractedText[..10000] : extractedText);

        var userPrompt = $@"TARGET FIELDS SCHEMA:
{fieldsSchemaText}

DOCUMENT TEXT:
{textSample}

Extract all schema fields and return the JSON object.";

        var endpoint = _configuration["AI:Ollama:Endpoint"] ?? _configuration["Ollama:Endpoint"] ?? "http://localhost:11434";
        var modelName = _configuration["AI:Ollama:Model"] ?? _configuration["Ollama:Model"] ?? "qwen2.5:3b";
        var chatUrl = $"{endpoint.TrimEnd('/')}/api/chat";

        var payload = new
        {
            model = modelName,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            },
            format = "json",
            stream = false,
            options = new
            {
                temperature = 0.1
            }
        };

        try
        {
            _logger.LogInformation("Invoking local Qwen ({Model}) on Ollama ({Url}) for Document ID {DocId}...", modelName, chatUrl, documentId);
            var resp = await _httpClient.PostAsJsonAsync(chatUrl, payload, JsonOptions, ct);
            if (!resp.IsSuccessStatusCode)
            {
                var errorBody = await resp.Content.ReadAsStringAsync(ct);
                _logger.LogError("Ollama returned HTTP {Status} for document {DocId}: {Error}", resp.StatusCode, documentId, errorBody);
                return FallbackFromSchema(documentId, effectiveCategoryId, schemaFields);
            }

            var ollamaResp = await resp.Content.ReadFromJsonAsync<OllamaChatResponseDto>(JsonOptions, ct);
            var jsonText = ollamaResp?.Message?.Content;

            if (string.IsNullOrWhiteSpace(jsonText))
            {
                _logger.LogWarning("Ollama Qwen returned empty content for document {DocId}", documentId);
                return FallbackFromSchema(documentId, effectiveCategoryId, schemaFields);
            }

            jsonText = CleanJsonString(jsonText);
            var parsed = JsonSerializer.Deserialize<ExtractionJsonDto>(jsonText, JsonOptions);
            if (parsed == null || parsed.ExtractedFields == null)
            {
                _logger.LogWarning("Could not deserialize extraction JSON for document {DocId}", documentId);
                return FallbackFromSchema(documentId, effectiveCategoryId, schemaFields);
            }

            // Correlate with schema definitions to guarantee exact FieldId & FieldLabels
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
                "Qwen 2.5 local extraction succeeded for Document ID {DocId}: {Count} fields populated with {Confidence:F1}% overall confidence.",
                documentId, resultFields.Count(f => !string.IsNullOrEmpty(f.Value)), parsed.OverallConfidence);

            return new DocumentMetadataExtractionResult(
                DocumentId: documentId,
                CategoryId: effectiveCategoryId,
                CategoryName: null,
                OverallConfidence: (decimal)parsed.OverallConfidence,
                Fields: resultFields,
                Summary: parsed.Summary ?? "Extracted using local Qwen 2.5");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception calling local Ollama Qwen for document {DocId}", documentId);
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

    #region DTOs

    private sealed class OllamaChatResponseDto
    {
        public OllamaMessageDto? Message { get; set; }
        public bool Done { get; set; }
    }

    private sealed class OllamaMessageDto
    {
        public string? Role { get; set; }
        public string? Content { get; set; }
    }

    private sealed class ExtractionJsonDto
    {
        [JsonPropertyName("overallConfidence")]
        public JsonElement RawOverallConfidence { get; set; }

        [JsonPropertyName("summary")]
        public string? Summary { get; set; }

        [JsonPropertyName("extractedFields")]
        public List<ExtractedFieldDto>? ExtractedFields { get; set; }

        [JsonIgnore]
        public double OverallConfidence
        {
            get
            {
                if (RawOverallConfidence.ValueKind == JsonValueKind.Number && RawOverallConfidence.TryGetDouble(out var d))
                    return d;
                if (RawOverallConfidence.ValueKind == JsonValueKind.String)
                {
                    var s = RawOverallConfidence.GetString()?.Trim().TrimEnd('%');
                    if (double.TryParse(s, out var strD)) return strD;
                }
                return 0.0;
            }
        }
    }

    private sealed class ExtractedFieldDto
    {
        [JsonPropertyName("fieldId")]
        public JsonElement RawFieldId { get; set; }

        [JsonPropertyName("fieldName")]
        public string? FieldName { get; set; }

        [JsonPropertyName("value")]
        public JsonElement RawValue { get; set; }

        [JsonPropertyName("confidence")]
        public JsonElement RawConfidence { get; set; }

        [JsonIgnore]
        public int FieldId
        {
            get
            {
                if (RawFieldId.ValueKind == JsonValueKind.Number && RawFieldId.TryGetInt32(out var num))
                    return num;
                if (RawFieldId.ValueKind == JsonValueKind.String && int.TryParse(RawFieldId.GetString(), out var strNum))
                    return strNum;
                return 0;
            }
        }

        [JsonIgnore]
        public string? Value
        {
            get
            {
                return RawValue.ValueKind switch
                {
                    JsonValueKind.String => CleanValue(RawValue.GetString()),
                    JsonValueKind.Number => RawValue.GetRawText(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    _ => null
                };
            }
        }

        [JsonIgnore]
        public double Confidence
        {
            get
            {
                if (RawConfidence.ValueKind == JsonValueKind.Number && RawConfidence.TryGetDouble(out var d))
                    return d;
                if (RawConfidence.ValueKind == JsonValueKind.String)
                {
                    var s = RawConfidence.GetString()?.Trim().TrimEnd('%');
                    if (double.TryParse(s, out var strD)) return strD;
                }
                return 0.0;
            }
        }

        private static string? CleanValue(string? val)
        {
            if (string.IsNullOrWhiteSpace(val)) return null;
            var trimmed = val.Trim();
            if (trimmed.Equals("null", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("none", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("n/a", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("not found", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("unknown", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            return trimmed;
        }
    }

    #endregion
}
