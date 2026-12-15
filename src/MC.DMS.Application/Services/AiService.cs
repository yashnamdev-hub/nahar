using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements all AI-powered document processing operations, consolidating the former
/// TriggerOcr, ClassifyDocument, SummarizeDocument, and BatchProcess handlers.
/// Step 3: Added RunOcrPipelineAsync for the full multilingual OCR pipeline.
/// </summary>
public sealed class AiService : IAiService
{
    private readonly IOcrService _ocrService;
    private readonly IDocumentClassifier _classifier;
    private readonly IDocumentSummarizer _summarizer;
    private readonly IDocumentRepository _documentRepository;
    private readonly IDocumentStorageService _storageService;
    private readonly IOcrProcessingService _ocrProcessingService;
    private readonly IOcrResultRepository _ocrResultRepository;
    private readonly IAiResultRepository _aiResultRepository;

    public AiService(
        IOcrService ocrService,
        IDocumentClassifier classifier,
        IDocumentSummarizer summarizer,
        IDocumentRepository documentRepository,
        IDocumentStorageService storageService,
        IOcrProcessingService ocrProcessingService,
        IOcrResultRepository ocrResultRepository,
        IAiResultRepository aiResultRepository)
    {
        _ocrService = ocrService;
        _classifier = classifier;
        _summarizer = summarizer;
        _documentRepository = documentRepository;
        _storageService = storageService;
        _ocrProcessingService = ocrProcessingService;
        _ocrResultRepository = ocrResultRepository;
        _aiResultRepository = aiResultRepository;
    }

    /// <inheritdoc/>
    public async Task<Result<OcrCommandResult>> TriggerOcrAsync(
        int documentId, string? language, CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result<OcrCommandResult>.Failure($"Document with ID '{documentId}' not found.");

        var stream = await _storageService.DownloadAsync(document.StorageKey, ct);

        var languageHint = language?.ToLowerInvariant() switch
        {
            "punjabi" => "pa",
            "mixed" => "mixed",
            _ => "en"
        };

        var ocrResult = await _ocrService.ExtractTextAsync(stream, document.Filename, languageHint, ct);

        return Result<OcrCommandResult>.Success(new OcrCommandResult(
            documentId,
            ocrResult.ExtractedText,
            ocrResult.DetectedLanguage,
            (double)ocrResult.Confidence,
            ocrResult.UsedFallback));
    }

    /// <inheritdoc/>
    public async Task<Result<ClassifyCommandResult>> ClassifyDocumentAsync(
        int documentId, CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result<ClassifyCommandResult>.Failure($"Document with ID '{documentId}' not found.");

        if (string.IsNullOrWhiteSpace(document.ExtractedText))
            return Result<ClassifyCommandResult>.Failure("Document has no extracted text. Run OCR first.");

        var stream = await _storageService.DownloadAsync(document.StorageKey, ct);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        var imageBytes = ms.ToArray();

        var classificationResult = await _classifier.ClassifyAsync(document.ExtractedText, imageBytes, document.Filename, ct);

        // Step 4: Persist the LLM Classification Result
        await _aiResultRepository.SaveClassificationAsync(documentId, classificationResult, ct);

        return Result<ClassifyCommandResult>.Success(new ClassifyCommandResult(
            documentId,
            classificationResult.Category,
            (double)classificationResult.Confidence,
            classificationResult.Keywords));
    }

    /// <inheritdoc/>
    public async Task<Result<SummarizeCommandResult>> SummarizeDocumentAsync(
        int documentId, string? language, CancellationToken ct = default)
    {
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result<SummarizeCommandResult>.Failure($"Document with ID '{documentId}' not found.");

        if (string.IsNullOrWhiteSpace(document.ExtractedText))
            return Result<SummarizeCommandResult>.Failure("Document has no extracted text. Run OCR first.");

        var summaryResult = await _summarizer.SummarizeAsync(document.ExtractedText, language, ct);

        // Step 5: Persist the LLM Summary Result
        await _aiResultRepository.SaveSummaryAsync(documentId, summaryResult, ct);

        return Result<SummarizeCommandResult>.Success(new SummarizeCommandResult(
            documentId,
            summaryResult.Summary,
            summaryResult.Language,
            summaryResult.KeyPoints));
    }

    /// <inheritdoc/>
    public async Task<Result<BatchProcessCommandResult>> BatchProcessAsync(
        List<BatchFileInput> files, string? language, CancellationToken ct = default)
    {
        if (files.Count == 0)
            return Result<BatchProcessCommandResult>.Failure("No files provided for batch processing.");

        var languageHint = language?.ToLowerInvariant() switch
        {
            "punjabi" => "pa",
            "mixed" => "mixed",
            _ => "en"
        };

        var batchItems = files.Select(f => new OcrBatchItem(f.FileStream, f.Filename, languageHint)).ToList();
        var batchResult = await _ocrService.ProcessBatchAsync(batchItems, progress: null, ct);

        var items = batchResult.Results.Select(r => new BatchItemResultDto(
            r.Filename, r.IsSuccess, (double?)r.Result?.Confidence, r.ErrorMessage)).ToList();

        return Result<BatchProcessCommandResult>.Success(new BatchProcessCommandResult(
            batchResult.TotalProcessed,
            batchResult.SuccessCount,
            batchResult.FailureCount,
            items,
            batchResult.TotalDuration));
    }

    // ─── Step 3: Multilingual OCR Pipeline ──────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<OcrPipelineResult>> RunOcrPipelineAsync(
        int documentId, string? language, CancellationToken ct = default)
    {
        // 1. Fetch the document to get the storage key
        var document = await _documentRepository.GetByIdAsync(documentId, ct);
        if (document is null)
            return Result<OcrPipelineResult>.Failure($"Document with ID '{documentId}' not found.");

        // 2. Download the file from storage
        var stream = await _storageService.DownloadAsync(document.StorageKey, ct);

        var languageHint = language?.ToLowerInvariant() switch
        {
            "punjabi" or "pa" => "punjabi",
            "hindi" or "hi" => "hindi",
            "mixed" or "all" => "mixed",
            _ => "english"
        };

        // 3. Run the Step 3 OCR processing pipeline
        var ocrResult = await _ocrProcessingService.PerformOcrAsync(
            documentId, stream, languageHint, ct);

        // 4. Persist the results via ADO.NET
        await _ocrResultRepository.SaveOcrResultAsync(documentId, ocrResult, ct);

        // 5. Map to application DTO
        var regionDtos = ocrResult.TextRegions.Select(r => new OcrTextRegionDto(
            Text: r.Text,
            X: r.BoundingBox.X,
            Y: r.BoundingBox.Y,
            Width: r.BoundingBox.Width,
            Height: r.BoundingBox.Height,
            DetectedLanguage: r.DetectedLanguage,
            Confidence: r.Confidence,
            IsHandwritten: r.IsHandwritten)).ToList();

        var metricsDto = new OcrPipelineMetricsDto(
            OcrExtractionMs: (long)ocrResult.Metrics.OcrExtractionDuration.TotalMilliseconds,
            ClassificationMs: (long)ocrResult.Metrics.ClassificationDuration.TotalMilliseconds,
            TotalMs: (long)ocrResult.Metrics.TotalDuration.TotalMilliseconds,
            TotalRegions: ocrResult.Metrics.TotalRegionsDetected,
            HandwrittenRegions: ocrResult.Metrics.HandwrittenRegionCount,
            PrintedRegions: ocrResult.Metrics.PrintedRegionCount);

        return Result<OcrPipelineResult>.Success(new OcrPipelineResult(
            DocumentId: documentId,
            ExtractedText: ocrResult.ExtractedText,
            DetectedLanguage: ocrResult.DetectedLanguage,
            OverallConfidence: ocrResult.OverallConfidence,
            IsHandwritten: ocrResult.IsHandwritten,
            DocumentType: ocrResult.DocumentClassification.Category,
            ClassificationConfidence: (double)ocrResult.DocumentClassification.Confidence,
            TextRegions: regionDtos,
            Metrics: metricsDto));
    }

    /// <inheritdoc/>
    public async Task<Result<OcrPipelineStoredResult>> GetOcrResultAsync(
        int documentId, CancellationToken ct = default)
    {
        var stored = await _ocrResultRepository.GetOcrResultAsync(documentId, ct);
        if (stored is null)
            return Result<OcrPipelineStoredResult>.Failure($"No OCR result found for document '{documentId}'.");

        return Result<OcrPipelineStoredResult>.Success(new OcrPipelineStoredResult(
            stored.DocumentId,
            stored.ExtractedText,
            stored.OcrLanguage,
            stored.OcrConfidence,
            stored.AiClassification,
            stored.AiConfidence));
    }

    /// <inheritdoc/>
    public async Task<Result<SummarizeCommandResult>> GetSummaryAsync(
        int documentId, CancellationToken ct = default)
    {
        var stored = await _aiResultRepository.GetSummaryAsync(documentId, ct);
        if (stored is null)
            return Result<SummarizeCommandResult>.Failure($"No summary found for document '{documentId}'.");

        return Result<SummarizeCommandResult>.Success(new SummarizeCommandResult(
            documentId,
            stored.Summary,
            stored.Language,
            stored.KeyPoints));
    }
}
