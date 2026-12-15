using System.Diagnostics;
using System.Text;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenCvSharp;
using Sdcb.PaddleInference;
using Sdcb.PaddleOCR;
using Sdcb.PaddleOCR.Models;
using Sdcb.PaddleOCR.Models.Online;
using Tesseract;
using UglyToad.PdfPig;

namespace MC.DMS.Infrastructure.AI;

/// <summary>
/// Step 3 Multilingual OCR Engine implementing <see cref="IOcrProcessingService"/>.
/// Performs text extraction with bounding boxes across English/Punjabi/Hindi,
/// handwritten vs. printed detection using confidence variance analysis,
/// and MC Ludhiana municipal document type classification using keyword matching.
/// </summary>
public sealed class MultilingualOcrEngine : IOcrProcessingService
{
    private readonly ILogger<MultilingualOcrEngine> _logger;
    private readonly IDocumentClassifier _documentClassifier;
    private readonly PythonPaddleOcrClient? _pythonOcrClient;
    private readonly string _tessdataPath;
    private readonly bool _tesseractAvailable;

    private const string EnglishLang = "eng";
    private const string PunjabiLang = "pan";
    private const string HindiLang = "hin";

    /// <summary>
    /// Global throttle: caps heavy CPU/GPU OCR operations to 2 concurrent tasks
    /// so batch uploads of hundreds of documents do not saturate the server CPU.
    /// </summary>
    private static readonly SemaphoreSlim _ocrConcurrencyThrottle = new(2, 2);

    /// <summary>
    /// Confidence variance threshold: regions with variance above this value are classified as handwritten.
    /// </summary>
    private const double HandwrittenVarianceThreshold = 0.08;

    /// <summary>
    /// Minimum word confidence below which a region is flagged as potentially handwritten.
    /// </summary>
    private const double HandwrittenConfidenceFloor = 0.55;

    public MultilingualOcrEngine(
        IConfiguration configuration,
        IDocumentClassifier documentClassifier,
        ILogger<MultilingualOcrEngine> logger,
        PythonPaddleOcrClient? pythonOcrClient = null)
    {
        _documentClassifier = documentClassifier;
        _logger = logger;
        _pythonOcrClient = pythonOcrClient;
        _tessdataPath = configuration["Ocr:TessdataPath"]
            ?? Path.Combine(AppContext.BaseDirectory, "tessdata");
        _tesseractAvailable = CheckTesseractAvailability();

        _logger.LogInformation("==========================================================================");
        _logger.LogInformation("  [OCR Engine Startup]");
        _logger.LogInformation("  Primary Engine  : Python PaddleOCR Microservice (FastAPI :8500, Enabled: {PyOcrEnabled})", _pythonOcrClient?.IsEnabled ?? false);
        _logger.LogInformation("  Fallback Engine : .NET Tesseract 5.2.0 LSTM (eng+pan+hin, Available: {TessAvailable})", _tesseractAvailable);
        _logger.LogInformation("==========================================================================");
    }

    /// <inheritdoc />
    public async Task<OcrProcessingResult> PerformOcrAsync(
        int documentId,
        Stream imageStream,
        string languageHint = "mixed",
        CancellationToken ct = default)
    {
        await _ocrConcurrencyThrottle.WaitAsync(ct);
        try
        {
            var totalStopwatch = Stopwatch.StartNew();

        _logger.LogInformation(
            "Step 3 OCR Pipeline starting for document {DocumentId} with language hint '{LanguageHint}'",
            documentId, languageHint);

        // â”€â”€ Phase 1: OCR Extraction with bounding boxes â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        var ocrStopwatch = Stopwatch.StartNew();

        using var memoryStream = new MemoryStream();
        await imageStream.CopyToAsync(memoryStream, ct);
        var imageBytes = memoryStream.ToArray();

        // Detect PDF by magic bytes (%PDF) and TIFF by magic bytes
        var isPdf = imageBytes.Length > 4 &&
                    imageBytes[0] == 0x25 && imageBytes[1] == 0x50 &&
                    imageBytes[2] == 0x44 && imageBytes[3] == 0x46;

        var isTiff = imageBytes.Length > 4 &&
                     ((imageBytes[0] == 0x49 && imageBytes[1] == 0x49 && imageBytes[2] == 0x2A && imageBytes[3] == 0x00) ||
                      (imageBytes[0] == 0x4D && imageBytes[1] == 0x4D && imageBytes[2] == 0x00 && imageBytes[3] == 0x2A));

        var (extractedText, textRegions, detectedLanguage, overallConfidence, engineUsed) = isPdf
            ? await ExtractTextFromPdfAsync(imageBytes, languageHint, ct)
            : isTiff
                ? await ExtractTextFromTiffAsync(imageBytes, languageHint, ct)
                : await ExtractTextWithRegionsAsync(imageBytes, languageHint, ct);

        ocrStopwatch.Stop();

        // ── Phase 2: Handwritten vs. Printed detection ───────────────────────────
        var isHandwritten = DetectHandwritten(textRegions);
        var handwrittenCount = textRegions.Count(r => r.IsHandwritten);
        var printedCount = textRegions.Count - handwrittenCount;

        _logger.LogInformation(
            "Step 3 Handwritten detection: {HandwrittenCount} handwritten regions, {PrintedCount} printed regions (document overall: {IsHandwritten})",
            handwrittenCount, printedCount, isHandwritten ? "HANDWRITTEN" : "PRINTED");

        // ── Phase 3: Document Type Classification ─────────────────────────────
        var classifyStopwatch = Stopwatch.StartNew();

        var classificationResult = await ClassifyDocumentTypeAsync(extractedText, imageBytes, ct);

        classifyStopwatch.Stop();

        totalStopwatch.Stop();

        var metrics = new OcrProcessingMetrics(
            OcrExtractionDuration: ocrStopwatch.Elapsed,
            ClassificationDuration: classifyStopwatch.Elapsed,
            TotalDuration: totalStopwatch.Elapsed,
            TotalRegionsDetected: textRegions.Count,
            HandwrittenRegionCount: handwrittenCount,
            PrintedRegionCount: printedCount);

        _logger.LogInformation(
            "==========================================================================\n" +
            "  [Step 3 OCR Runtime Log]\n" +
            "  DocumentId  : {DocumentId}\n" +
            "  Engine Used : {EngineUsed}\n" +
            "  Confidence  : {Confidence:P1} (Character-Weighted Smart Score)\n" +
            "  Language(s) : {Language}\n" +
            "  Text Length : {TextLength} chars\n" +
            "  Duration    : {Duration}ms\n" +
            "  Doc Type    : {DocType} ({TypeConfidence:P1})\n" +
            "==========================================================================",
            documentId, engineUsed, overallConfidence, detectedLanguage,
            extractedText.Length, totalStopwatch.ElapsedMilliseconds,
            classificationResult.Category, classificationResult.Confidence);

            return new OcrProcessingResult(
                DocumentId: documentId,
                ExtractedText: extractedText,
                DetectedLanguage: detectedLanguage,
                OverallConfidence: overallConfidence,
                IsHandwritten: isHandwritten,
                DocumentClassification: classificationResult,
                TextRegions: textRegions,
                Metrics: metrics,
                EngineUsed: engineUsed);
        }
        finally
        {
            _ocrConcurrencyThrottle.Release();
        }
    }

    // ——— OCR Extraction with Bounding Boxes —————————————————————————————————————

    private async Task<(string ExtractedText, List<TextRegion> Regions, string DetectedLanguage, double OverallConfidence, string EngineUsed)>
        ExtractTextWithRegionsAsync(byte[] imageBytes, string languageHint, CancellationToken ct)
    {
        // 1. Try Python PaddleOCR sidecar microservice first (highest accuracy, Gurmukhi-hybrid)
        if (_pythonOcrClient is not null && _pythonOcrClient.IsEnabled)
        {
            var pyResult = await _pythonOcrClient.PerformOcrAsync(imageBytes, "document.jpg", languageHint, ct);
            if (pyResult is not null && !string.IsNullOrWhiteSpace(pyResult.ExtractedText))
            {
                var regions = new List<TextRegion>();
                if (pyResult.TextRegions is not null && pyResult.TextRegions.Count > 0)
                {
                    foreach (var r in pyResult.TextRegions)
                    {
                        var bbox = r.BoundingBox;
                        regions.Add(new TextRegion(
                            Text: r.Text,
                            BoundingBox: new TextBoundingBox(bbox?.X ?? 0, bbox?.Y ?? 0, bbox?.Width ?? 100, bbox?.Height ?? 20),
                            DetectedLanguage: pyResult.OcrLanguage,
                            Confidence: r.Confidence,
                            IsHandwritten: r.IsHandwritten));
                    }
                }
                else
                {
                    regions.Add(new TextRegion(
                        Text: pyResult.ExtractedText,
                        BoundingBox: new TextBoundingBox(0, 0, 1000, 1000),
                        DetectedLanguage: pyResult.OcrLanguage,
                        Confidence: pyResult.OcrConfidence,
                        IsHandwritten: pyResult.IsHandwritten));
                }

                _logger.LogInformation("Step 3 Python PaddleOCR sidecar extraction succeeded (Confidence: {Confidence:P1})", pyResult.OcrConfidence);
                return (pyResult.ExtractedText, regions, pyResult.OcrLanguage, pyResult.OcrConfidence, pyResult.EngineUsed);
            }
            _logger.LogInformation("Python PaddleOCR sidecar returned empty result or failed, trying .NET Tesseract fallback");
        }

        // 2. Fallback to .NET Tesseract LSTM engine
        if (_tesseractAvailable)
        {
            var tessResult = await TryTesseractOcrAsync(imageBytes, languageHint, ct);
            return (tessResult.ExtractedText, tessResult.Regions, tessResult.DetectedLanguage, tessResult.OverallConfidence, "Tesseract");
        }

        _logger.LogWarning("Tesseract unavailable - returning empty OCR result for Step 3");
        return (string.Empty, new List<TextRegion>(), "unknown", 0.0, "None");
    }

    /// <summary>
    /// Extracts text directly from a PDF using PdfPig (no image rendering needed).
    /// Handles both native text PDFs and falls back gracefully for scanned PDFs.
    /// </summary>
    private async Task<(string ExtractedText, List<TextRegion> Regions, string DetectedLanguage, double OverallConfidence, string EngineUsed)>
        ExtractTextFromPdfAsync(byte[] pdfBytes, string languageHint, CancellationToken ct)
    {
        try
        {
            var sb = new StringBuilder();
            using var doc = PdfDocument.Open(pdfBytes);
            foreach (var page in doc.GetPages())
            {
                var pageText = string.Join(" ", page.GetWords().Select(w => w.Text));
                if (!string.IsNullOrWhiteSpace(pageText))
                {
                    sb.AppendLine(pageText);
                }
            }

            var fullText = sb.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(fullText) && fullText.Length > 50)
            {
                var detectedLang = DetectLanguageFromText(fullText);
                var region = new TextRegion(
                    Text: fullText,
                    BoundingBox: new TextBoundingBox(0, 0, 1000, 1000),
                    DetectedLanguage: detectedLang,
                    Confidence: 0.95,
                    IsHandwritten: false);

                _logger.LogInformation("PDF native digital text extraction succeeded: {CharCount} chars, Language: {Lang}",
                    fullText.Length, detectedLang);

                return (fullText, new List<TextRegion> { region }, detectedLang, 0.95, "PdfPig-Digital");
            }

            _logger.LogInformation("PDF has no native digital text. Initiating scanned PDF OCR pipeline...");

            // 1. Try Python PaddleOCR sidecar microservice first (renders key pages cleanly)
            if (_pythonOcrClient is not null && _pythonOcrClient.IsEnabled)
            {
                _logger.LogInformation("Sending scanned PDF ({SizeKB:F1} KB) to Python OCR sidecar for page rendering and OCR...",
                    pdfBytes.Length / 1024.0);

                var pyResult = await _pythonOcrClient.PerformOcrAsync(pdfBytes, "scanned_document.pdf", languageHint, ct);
                if (pyResult is not null && !string.IsNullOrWhiteSpace(pyResult.ExtractedText))
                {
                    var regions = (pyResult.TextRegions ?? Array.Empty<PythonTextRegionDto>()).Select(r => new TextRegion(
                        Text: r.Text,
                        BoundingBox: new TextBoundingBox(r.BoundingBox?.X ?? 0, r.BoundingBox?.Y ?? 0, r.BoundingBox?.Width ?? 100, r.BoundingBox?.Height ?? 20),
                        DetectedLanguage: pyResult.OcrLanguage,
                        Confidence: r.Confidence,
                        IsHandwritten: r.IsHandwritten)).ToList();

                    _logger.LogInformation("Scanned PDF OCR succeeded via Python sidecar: {CharCount} chars, Language: {Lang}",
                        pyResult.ExtractedText.Length, pyResult.OcrLanguage);

                    return (pyResult.ExtractedText, regions, pyResult.OcrLanguage, pyResult.OcrConfidence, pyResult.EngineUsed);
                }
            }

            // 2. Fallback: limited page image extraction on first 3 pages
            _logger.LogWarning("Python OCR sidecar unavailable for scanned PDF. Attempting limited page image extraction fallback...");
            var scannedTextBuilder = new StringBuilder();
            var scannedRegions = new List<TextRegion>();

            foreach (var page in doc.GetPages().Take(3))
            {
                foreach (var pdfImage in page.GetImages())
                {
                    byte[]? targetBytes = null;
                    if (pdfImage.TryGetPng(out var pngBytes) && pngBytes.Length > 0)
                    {
                        targetBytes = pngBytes;
                    }
                    else if (pdfImage.TryGetBytes(out var rawBytes) && rawBytes.Count > 0)
                    {
                        targetBytes = rawBytes.ToArray();
                    }

                    if (targetBytes is not null && targetBytes.Length > 0)
                    {
                        try
                        {
                            var (ocrText, regions, _, _, _) = await ExtractTextWithRegionsAsync(targetBytes, languageHint, ct);
                            if (!string.IsNullOrWhiteSpace(ocrText))
                            {
                                scannedTextBuilder.AppendLine(ocrText);
                                scannedRegions.AddRange(regions);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Failed to run fallback OCR on PDF page image");
                        }
                    }
                }
            }

            var scannedText = scannedTextBuilder.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(scannedText))
            {
                var scannedLang = DetectLanguageFromText(scannedText);
                var overallConfidence = CalculateSmartWeightedConfidence(scannedRegions);
                _logger.LogInformation("Scanned PDF fallback OCR succeeded: {CharCount} chars, Language: {Lang}",
                    scannedText.Length, scannedLang);
                return (scannedText, scannedRegions, scannedLang, overallConfidence, "PdfPig+Tesseract");
            }

            _logger.LogWarning("PDF contains neither native text nor OCR-extractable page images.");
            return (string.Empty, new List<TextRegion>(), "unknown", 0.0, "None");
        }


        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to extract text from PDF using PdfPig");
            return (string.Empty, new List<TextRegion>(), "unknown", 0.0, "PdfPig");
        }
    }

    /// <summary>
    /// Extracts text from multi-frame or single-frame TIFF images.
    /// Iterates frames, runs OCR per frame, and concatenates text with page markers.
    /// </summary>
    private async Task<(string ExtractedText, List<TextRegion> Regions, string DetectedLanguage, double OverallConfidence, string EngineUsed)>
        ExtractTextFromTiffAsync(byte[] tiffBytes, string languageHint, CancellationToken ct)
    {
        try
        {
            using var ms = new MemoryStream(tiffBytes);
            using var img = System.Drawing.Image.FromStream(ms);
            var frameCount = img.GetFrameCount(System.Drawing.Imaging.FrameDimension.Page);

            if (frameCount > 1)
            {
                var textBuilder = new StringBuilder();
                var allRegions = new List<TextRegion>();
                var enginesUsed = new HashSet<string>();

                for (int i = 0; i < frameCount; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    img.SelectActiveFrame(System.Drawing.Imaging.FrameDimension.Page, i);
                    using var frameMs = new MemoryStream();
                    img.Save(frameMs, System.Drawing.Imaging.ImageFormat.Png);
                    var frameBytes = frameMs.ToArray();

                    var frameResult = await ExtractTextWithRegionsAsync(frameBytes, languageHint, ct);

                    if (!string.IsNullOrWhiteSpace(frameResult.ExtractedText))
                    {
                        if (textBuilder.Length > 0) textBuilder.AppendLine();
                        textBuilder.AppendLine($"--- Page {i + 1} ---");
                        textBuilder.AppendLine(frameResult.ExtractedText);
                        allRegions.AddRange(frameResult.Regions);
                        if (!string.IsNullOrEmpty(frameResult.EngineUsed)) enginesUsed.Add(frameResult.EngineUsed);
                    }
                }

                var fullText = textBuilder.ToString().Trim();
                if (!string.IsNullOrWhiteSpace(fullText))
                {
                    var detectedLang = DetectLanguageFromText(fullText);
                    var overallConf = CalculateSmartWeightedConfidence(allRegions);
                    var engineStr = enginesUsed.Count > 0 ? string.Join("+", enginesUsed) : "TIFF-OCR";

                    return (fullText, allRegions, detectedLang, overallConf, engineStr);
                }
            }

            return await ExtractTextWithRegionsAsync(tiffBytes, languageHint, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Multi-frame TIFF extraction failed; falling back to single-frame OCR.");
            return await ExtractTextWithRegionsAsync(tiffBytes, languageHint, ct);
        }
    }

    private Task<(string ExtractedText, List<TextRegion> Regions, string DetectedLanguage, double OverallConfidence)>
        TryTesseractOcrAsync(byte[] imageBytes, string languageHint, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                // Preprocess image with OpenCV (Grayscale + Denoise + CLAHE Contrast Enhancement)
                var cleanBytes = PreprocessImageForOcr(imageBytes);

                var language = ResolveLanguageCode(languageHint);
                var regions = new List<TextRegion>();
                var fullTextBuilder = new StringBuilder();
                var totalConfidence = 0.0;
                var wordCount = 0;

                using var engine = new TesseractEngine(_tessdataPath, language, EngineMode.LstmOnly);
                using var pix = Pix.LoadFromMemory(cleanBytes);
                using var page = engine.Process(pix, PageSegMode.Auto);

                // Extract full text
                var fullText = page.GetText();
                fullTextBuilder.Append(fullText);

                // Extract per-block (region) data with bounding boxes
                using var iter = page.GetIterator();
                iter.Begin();

                do
                {
                    if (iter.TryGetBoundingBox(PageIteratorLevel.Block, out var bounds))
                    {
                        var blockText = iter.GetText(PageIteratorLevel.Block);
                        if (string.IsNullOrWhiteSpace(blockText)) continue;

                        var blockConfidence = iter.GetConfidence(PageIteratorLevel.Block) / 100.0;
                        totalConfidence += blockConfidence;
                        wordCount++;

                        // Detect language for this region
                        var regionLanguage = DetectLanguageFromText(blockText);

                        // Per-region handwritten detection using word confidence variance
                        var isBlockHandwritten = DetectBlockHandwritten(iter);

                        regions.Add(new TextRegion(
                            Text: blockText.Trim(),
                            BoundingBox: new TextBoundingBox(
                                X: bounds.X1,
                                Y: bounds.Y1,
                                Width: bounds.X2 - bounds.X1,
                                Height: bounds.Y2 - bounds.Y1),
                            DetectedLanguage: regionLanguage,
                            Confidence: blockConfidence,
                            IsHandwritten: isBlockHandwritten));
                    }
                } while (iter.Next(PageIteratorLevel.Block));

                var overallConfidence = CalculateSmartWeightedConfidence(regions);
                var detectedLanguage = DetectLanguageFromText(fullTextBuilder.ToString());

                return (fullTextBuilder.ToString().Trim(), regions, detectedLanguage, overallConfidence);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Tesseract OCR processing failed on provided image bytes.");
                return (string.Empty, new List<TextRegion>(), "unknown", 0.0);
            }
        }, ct);
    }

    /// <summary>
    /// Calculates a character-length weighted confidence score across text regions.
    /// Prevents 1-character outlier noise marks from skewing document overall confidence.
    /// </summary>
    private static double CalculateSmartWeightedConfidence(List<TextRegion> regions)
    {
        if (regions.Count == 0) return 0.0;
        
        double totalWeightedScore = 0.0;
        int totalCharLength = 0;

        foreach (var r in regions)
        {
            int weight = Math.Max(1, r.Text.Trim().Length);
            totalWeightedScore += r.Confidence * weight;
            totalCharLength += weight;
        }

        return totalCharLength > 0 ? totalWeightedScore / totalCharLength : 0.0;
    }

    // â”€â”€â”€ Handwritten vs. Printed Detection â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    /// <summary>
    /// Analyzes per-word confidence variance within a block to determine if the text region is handwritten.
    /// Printed text produces consistent confidence scores; handwritten has high variance.
    /// </summary>
    private static bool DetectBlockHandwritten(ResultIterator iter)
    {
        var confidences = new List<double>();

        try
        {
            // Collect word-level confidences within the current block
            var currentIter = iter;
            do
            {
                var wordConf = currentIter.GetConfidence(PageIteratorLevel.Word) / 100.0;
                confidences.Add(wordConf);
            } while (currentIter.Next(PageIteratorLevel.Word) &&
                     !currentIter.IsAtBeginningOf(PageIteratorLevel.Block));
        }
        catch
        {
            // If iteration fails, fall back to block-level confidence check
        }

        if (confidences.Count < 2)
        {
            return confidences.Count > 0 && confidences[0] < HandwrittenConfidenceFloor;
        }

        var mean = confidences.Average();
        var variance = confidences.Sum(c => Math.Pow(c - mean, 2)) / confidences.Count;

        // High variance + low mean confidence = likely handwritten
        return variance > HandwrittenVarianceThreshold || mean < HandwrittenConfidenceFloor;
    }

    /// <summary>
    /// Determines if the overall document is predominantly handwritten
    /// based on the percentage of handwritten regions.
    /// </summary>
    private static bool DetectHandwritten(List<TextRegion> regions)
    {
        if (regions.Count == 0) return false;
        var handwrittenRatio = (double)regions.Count(r => r.IsHandwritten) / regions.Count;
        return handwrittenRatio > 0.5;
    }

    // â”€â”€â”€ Document Type Classification â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    /// <summary>
    /// Classifies the document type using the existing IDocumentClassifier (Azure OpenAI)
    /// plus local keyword-based fallback for MC Ludhiana municipal document types.
    /// </summary>
    private async Task<ClassificationResult> ClassifyDocumentTypeAsync(
        string extractedText, byte[] imageBytes, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(extractedText))
        {
            return new ClassificationResult(
                Category: MunicipalDocumentTypes.Unknown,
                DocumentType: MunicipalDocumentTypes.Unknown,
                Language: "Unknown",
                Confidence: 0.0m,
                Summary: "",
                Fields: new Dictionary<string, string>(),
                Keywords: Array.Empty<string>());
        }

        // Try AI classifier first
        try
        {
            var aiResult = await _documentClassifier.ClassifyAsync(extractedText, imageBytes, filename: null, ct);
            if ((double)aiResult.Confidence >= 0.5)
            {
                _logger.LogInformation(
                    "Classification completed in {ElapsedMs}ms - Result: {Class} ({Confidence:P1})",
                    "Step 3 AI classification result: {Type} ({Confidence:P1})", aiResult.Category, aiResult.Confidence);
                return aiResult;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Step 3 AI classifier failed, falling back to keyword-based classification");
        }

        // Fallback: keyword-based classification for MC Ludhiana municipal documents
        return ClassifyByKeywords(extractedText);
    }

    /// <summary>
    /// Keyword-based fallback classifier for MC Ludhiana municipal document types.
    /// Uses text pattern matching for Stamp Paper denominations, Sale Deeds, etc.
    /// </summary>
    private static ClassificationResult ClassifyByKeywords(string text)
    {
        var lowerText = text.ToLowerInvariant();
        var tags = new List<string>();

        // Stamp Paper detection (₹500 / ₹1000)
        if (lowerText.Contains("stamp paper") || lowerText.Contains("stamp duty") ||
            lowerText.Contains("ਸਟੈਂਪ") || lowerText.Contains("ਸਟਾਮਪ") || lowerText.Contains("ਸਟਾਂਪ") ||
            lowerText.Contains("ਟਾਮਪ") || lowerText.Contains("ਟਾਂਪ") ||
            lowerText.Contains("स्टाम्प") || lowerText.Contains("स्टांप"))
        {
            tags.Add("stamp-paper");
            if (lowerText.Contains("1000") || lowerText.Contains("one thousand") || lowerText.Contains("₹1000"))
                return new ClassificationResult(MunicipalDocumentTypes.StampPaper1000, MunicipalDocumentTypes.StampPaper1000, "Unknown", 0.82m, "", new Dictionary<string, string>(), tags);
            if (lowerText.Contains("500") || lowerText.Contains("five hundred") || lowerText.Contains("₹500"))
                return new ClassificationResult(MunicipalDocumentTypes.StampPaper500, MunicipalDocumentTypes.StampPaper500, "Unknown", 0.82m, "", new Dictionary<string, string>(), tags);
            return new ClassificationResult(MunicipalDocumentTypes.StampPaper500, MunicipalDocumentTypes.StampPaper500, "Unknown", 0.65m, "", new Dictionary<string, string>(), tags);
        }

        // Sale Deed
        if (lowerText.Contains("sale deed") || lowerText.Contains("conveyance deed") ||
            lowerText.Contains("ਵਿਕਰੀ ਡੀਡ") || lowerText.Contains("ਬੈਨਾਮਾ") || lowerText.Contains("ਇਕਰਾਰਨਾਮਾ") ||
            lowerText.Contains("विक्रय पत्र") || lowerText.Contains("बैनामा") ||
            lowerText.Contains("grantor") || lowerText.Contains("grantee"))
        {
            tags.Add("sale-deed");
            tags.Add("property");
            return new ClassificationResult(MunicipalDocumentTypes.SaleDeed, MunicipalDocumentTypes.SaleDeed, "Unknown", 0.80m, "", new Dictionary<string, string>(), tags);
        }

        // Property Tax
        if (lowerText.Contains("property tax") || lowerText.Contains("house tax") ||
            lowerText.Contains("ਪ੍ਰਾਪਰਟੀ ਟੈਕਸ") || lowerText.Contains("ਹਾਊਸ ਟੈਕਸ") || lowerText.Contains("ਸੰਪੱਤੀ ਕਰ") ||
            lowerText.Contains("संपत्ति कर") || lowerText.Contains("assessment") || lowerText.Contains("tax receipt"))
        {
            tags.Add("property-tax");
            tags.Add("tax");
            return new ClassificationResult(MunicipalDocumentTypes.PropertyTax, MunicipalDocumentTypes.PropertyTax, "Unknown", 0.78m, "", new Dictionary<string, string>(), tags);
        }

        // Notice
        if (lowerText.Contains("notice") || lowerText.Contains("ਨੋਟਿਸ") || lowerText.Contains("नोटिस") ||
            lowerText.Contains("hereby notified") || lowerText.Contains("show cause"))
        {
            tags.Add("notice");
            tags.Add("official");
            return new ClassificationResult(MunicipalDocumentTypes.Notice, MunicipalDocumentTypes.Notice, "Unknown", 0.75m, "", new Dictionary<string, string>(), tags);
        }

        // Receipt
        if (lowerText.Contains("receipt") || lowerText.Contains("ਰਸੀਦ") || lowerText.Contains("रसीद") ||
            lowerText.Contains("received from") || lowerText.Contains("payment received"))
        {
            tags.Add("receipt");
            tags.Add("payment");
            return new ClassificationResult(MunicipalDocumentTypes.Receipt, MunicipalDocumentTypes.Receipt, "Unknown", 0.75m, "", new Dictionary<string, string>(), tags);
        }

        // Municipal Form
        if (lowerText.Contains("municipal corporation") || lowerText.Contains("mc ludhiana") ||
            lowerText.Contains("à¨¨à¨—à¨° à¨¨à¨¿à¨—à¨®") || lowerText.Contains("à¤¨à¤—à¤° à¤¨à¤¿à¤—à¤®") ||
            lowerText.Contains("form no") || lowerText.Contains("application form"))
        {
            tags.Add("municipal-form");
            tags.Add("official");
            return new ClassificationResult(MunicipalDocumentTypes.MunicipalForm, MunicipalDocumentTypes.MunicipalForm, "Unknown", 0.70m, "", new Dictionary<string, string>(), tags);
        }

        return new ClassificationResult(MunicipalDocumentTypes.Unknown, MunicipalDocumentTypes.Unknown, "Unknown", 0.30m, "", new Dictionary<string, string>(), tags);
    }

    // â”€â”€â”€ Language Detection â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    /// <summary>
    /// Uses OpenCvSharp to apply grayscale conversion, FastNlMeansDenoising, and CLAHE contrast enhancement
    /// to clean scanned document images before passing to Tesseract OCR.
    /// </summary>
    private static byte[] PreprocessImageForOcr(byte[] imageBytes)
    {
        try
        {
            using var src = Cv2.ImDecode(imageBytes, ImreadModes.Color);
            if (src.Empty()) return imageBytes;

            // 1. Grayscale
            using var gray = new Mat();
            Cv2.CvtColor(src, gray, ColorConversionCodes.BGR2GRAY);

            // 2. Denoise
            using var denoised = new Mat();
            Cv2.FastNlMeansDenoising(gray, denoised, h: 7, templateWindowSize: 7, searchWindowSize: 21);

            // 3. CLAHE (Contrast Limited Adaptive Histogram Equalization)
            using var clahe = Cv2.CreateCLAHE(clipLimit: 2.0, tileGridSize: new Size(8, 8));
            using var enhanced = new Mat();
            clahe.Apply(denoised, enhanced);

            // 4. Encode to PNG
            return enhanced.ImEncode(".png");
        }
        catch
        {
            return imageBytes;
        }
    }

    /// <summary>
    /// Detects the languages present in extracted text using Unicode range analysis.
    /// Returns comma-separated list (e.g. "English, Punjabi").
    /// Gurmukhi: U+0A00–U+0A7F, Devanagari: U+0900–U+097F, Latin: A-Z/a-z.
    /// </summary>
    private static string DetectLanguageFromText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "Unknown";

        var gurmukhiCount = 0;
        var devanagariCount = 0;
        var latinCount = 0;

        foreach (var ch in text)
        {
            if (ch >= '\u0A00' && ch <= '\u0A7F') gurmukhiCount++;
            else if (ch >= '\u0900' && ch <= '\u097F') devanagariCount++;
            else if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z')) latinCount++;
        }

        var total = gurmukhiCount + devanagariCount + latinCount;
        if (total == 0) return "Unknown";

        var languages = new List<string>();
        if ((double)latinCount / total >= 0.15) languages.Add("English");
        if ((double)gurmukhiCount / total >= 0.15) languages.Add("Punjabi");
        if ((double)devanagariCount / total >= 0.15) languages.Add("Hindi");

        if (languages.Count == 0) return "English";
        return string.Join(", ", languages);
    }

    /// <summary>
    /// Resolves the Tesseract language code(s) from a human-readable hint.
    /// For mixed or unknown documents, uses combined English+Punjabi+Hindi.
    /// </summary>
    private static string ResolveLanguageCode(string? languageHint)
    {
        if (string.IsNullOrWhiteSpace(languageHint))
            return $"{EnglishLang}+{PunjabiLang}";

        return languageHint.ToLowerInvariant() switch
        {
            "english" or "eng" or "en" => EnglishLang,
            "punjabi" or "pan" or "pa" or "gurmukhi" => PunjabiLang,
            "hindi" or "hin" or "hi" => HindiLang,
            "mixed" or "all" => $"{EnglishLang}+{PunjabiLang}+{HindiLang}",
            _ => $"{EnglishLang}+{PunjabiLang}"
        };
    }

    // â”€â”€â”€ Tesseract Availability Check â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    private bool CheckTesseractAvailability()
    {
        try
        {
            if (!Directory.Exists(_tessdataPath))
            {
                _logger.LogWarning(
                    "Tessdata directory not found at '{TessdataPath}'. Step 3 Multilingual OCR will be unavailable",
                    _tessdataPath);
                return false;
            }

            var hasEngData = File.Exists(Path.Combine(_tessdataPath, "eng.traineddata"));
            var hasPanData = File.Exists(Path.Combine(_tessdataPath, "pan.traineddata"));

            if (!hasEngData && !hasPanData)
            {
                _logger.LogWarning(
                    "No trained LSTM models found in '{TessdataPath}'. Expected eng.traineddata and/or pan.traineddata",
                    _tessdataPath);
                return false;
            }

            using var engine = new TesseractEngine(_tessdataPath, EnglishLang, EngineMode.LstmOnly);
            _logger.LogInformation("Step 3 MultilingualOcrEngine: Tesseract 5 LSTM initialized successfully");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Tesseract native binaries not available for Step 3 MultilingualOcrEngine");
            return false;
        }
    }
}

