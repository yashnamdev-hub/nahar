using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using OpenCvSharp;
using Sdcb.PaddleInference;
using Sdcb.PaddleOCR;
using Sdcb.PaddleOCR.Models;
using Sdcb.PaddleOCR.Models.Online;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// PaddleOCR implementation of IOcrService.
/// Downloads multilingual models automatically on first use.
/// </summary>
public sealed class PaddleOcrService : IOcrService
{
    private readonly ILogger<PaddleOcrService> _logger;
    private static PaddleOcrAll? _ocrEngine;
    private static readonly SemaphoreSlim _initLock = new(1, 1);

    public PaddleOcrService(ILogger<PaddleOcrService> logger)
    {
        _logger = logger;
    }

    private async Task<PaddleOcrAll> GetOrInitializeOcrEngineAsync(CancellationToken ct)
    {
        if (_ocrEngine is not null)
            return _ocrEngine;

        await _initLock.WaitAsync(ct);
        try
        {
            if (_ocrEngine is not null)
                return _ocrEngine;

            _logger.LogInformation("Initializing PaddleOCR engine with Multilingual V3 models (downloading if necessary)...");
            
            // Wait for model download
            FullOcrModel model = await OnlineFullModels.EnglishV4.DownloadAsync(ct);
            
            _ocrEngine = new PaddleOcrAll(model);
            
            _logger.LogInformation("PaddleOCR initialized successfully.");
            return _ocrEngine;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task<OcrResult> ExtractTextAsync(Stream imageStream, string filename, string? languageHint = null, CancellationToken ct = default)
    {
        _logger.LogInformation("Starting PaddleOCR text extraction for {Filename}", filename);

        try
        {
            var engine = await GetOrInitializeOcrEngineAsync(ct);

            // Read stream into OpenCV Mat
            using var ms = new MemoryStream();
            await imageStream.CopyToAsync(ms, ct);
            using var src = Cv2.ImDecode(ms.ToArray(), ImreadModes.Color);
            
            if (src.Empty())
            {
                _logger.LogWarning("PaddleOCR failed to decode image {Filename}", filename);
                return new OcrResult(string.Empty, "unknown", 0m, false);
            }

            // Run OCR (Synchronous execution in PaddleOcrAll, but we run it on ThreadPool to avoid blocking)
            var result = await Task.Run(() => engine.Run(src), ct);

            // Calculate overall confidence based on text block confidences
            double overallConfidence = 0.0;
            if (result.Regions.Length > 0)
            {
                overallConfidence = result.Regions.Average(r => r.Score);
            }

            _logger.LogInformation("PaddleOCR completed for {Filename}. Extracted {Count} text regions with {Confidence:P1} confidence.", 
                filename, result.Regions.Length, overallConfidence);

            return new OcrResult(result.Text, "mixed", (decimal)overallConfidence, false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PaddleOCR extraction failed for {Filename}", filename);
            throw;
        }
    }

    public async Task<BatchOcrResult> ProcessBatchAsync(
        IEnumerable<OcrBatchItem> items,
        IProgress<BatchOcrProgress>? progress = null,
        CancellationToken ct = default)
    {
        var results = new List<BatchOcrItemResult>();
        var itemsList = items.ToList();
        var total = itemsList.Count;
        var successCount = 0;
        var failureCount = 0;
        var startTime = DateTime.UtcNow;

        for (var i = 0; i < total; i++)
        {
            var item = itemsList[i];
            progress?.Report(new BatchOcrProgress(total, i, item.Filename, BatchOcrItemStatus.Processing));
            try
            {
                var ocrResult = await ExtractTextAsync(item.FileStream, item.Filename, item.LanguageHint, ct);
                results.Add(new BatchOcrItemResult(item.Filename, ocrResult, null, true));
                successCount++;
                progress?.Report(new BatchOcrProgress(total, i + 1, item.Filename, BatchOcrItemStatus.Completed));
            }
            catch (Exception ex)
            {
                results.Add(new BatchOcrItemResult(item.Filename, null, ex.Message, false));
                failureCount++;
                progress?.Report(new BatchOcrProgress(total, i + 1, item.Filename, BatchOcrItemStatus.Failed));
            }
        }

        return new BatchOcrResult(results, total, successCount, failureCount, DateTime.UtcNow - startTime);
    }
}
