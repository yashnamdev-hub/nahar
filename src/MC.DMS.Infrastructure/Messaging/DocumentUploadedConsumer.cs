using MC.DMS.Domain.Events;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RabbitMQ.Client.Events;
using Serilog;

namespace MC.DMS.Infrastructure.Messaging;

/// <summary>
/// Consumes DocumentUploaded events and triggers OCR processing (Step 3) and AI classification (Step 4).
/// </summary>
public sealed class DocumentUploadedConsumer : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;

    protected override string QueueName => RabbitMqTopology.DocumentUploadedQueue;
    protected override string DeadLetterQueueName => RabbitMqTopology.DocumentUploadedDlq;
    protected override string[] BindingRoutingKeys => [RabbitMqTopology.DocumentUploadedRoutingKey];

    public DocumentUploadedConsumer(
        IOptions<RabbitMqOptions> options,
        ILogger logger,
        IServiceScopeFactory scopeFactory)
        : base(options, logger.ForContext<DocumentUploadedConsumer>())
    {
        _scopeFactory = scopeFactory;
    }

    protected override async Task HandleMessageAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var uploadedEvent = DeserializeMessage<DocumentUploadedEvent>(ea.Body);
        if (uploadedEvent is null)
        {
            Logger.Warning("Received null or invalid DocumentUploadedEvent message. Skipping.");
            return;
        }

        Logger.Information(
            "Processing DocumentUploadedEvent for document {DocumentId}, file: {Filename}",
            uploadedEvent.DocumentId, uploadedEvent.Filename);

        if (!uploadedEvent.DoOcr)
        {
            Logger.Information("OCR and AI processing skipped for document {DocumentId} as per user request.", uploadedEvent.DocumentId);
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        
        var storageService = scope.ServiceProvider.GetRequiredService<IDocumentStorageService>();
        var documentRepository = scope.ServiceProvider.GetService<IDocumentRepository>();
        var encryptionService = scope.ServiceProvider.GetService<IEncryptionService>();
        var ocrProcessingService = scope.ServiceProvider.GetService<IOcrProcessingService>();
        var ocrResultRepository = scope.ServiceProvider.GetService<IOcrResultRepository>();
        var classifier = scope.ServiceProvider.GetService<IDocumentClassifier>();
        var aiResultRepository = scope.ServiceProvider.GetService<IAiResultRepository>();

        if (ocrProcessingService is null || ocrResultRepository is null)
        {
            Logger.Warning("OCR processing services are not registered.");
            return;
        }

        byte[] imageBytes = Array.Empty<byte>();
        OcrProcessingResult? ocrResult = null;

        try
        {
            // 1. Download encrypted image stream from storage
            await using var rawStorageStream = await storageService.DownloadAsync(uploadedEvent.StorageKey, ct);
            
            // 2. Decrypt image stream (files at rest are AES encrypted)
            Stream plainStream = rawStorageStream;
            if (encryptionService is not null)
            {
                string keyId = "key-v1";
                if (documentRepository is not null)
                {
                    try
                    {
                        var docRecord = await documentRepository.GetByIdAsync(uploadedEvent.DocumentId, ct);
                        if (docRecord is not null && !string.IsNullOrWhiteSpace(docRecord.EncryptionKeyId))
                        {
                            keyId = docRecord.EncryptionKeyId;
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Warning(ex, "Failed to retrieve encryption key for document {DocumentId}. Defaulting to '{DefaultKey}'", 
                            uploadedEvent.DocumentId, keyId);
                    }
                }

                Logger.Information("Decrypting document {DocumentId} with key '{KeyId}' for OCR processing...", 
                    uploadedEvent.DocumentId, keyId);
                plainStream = await encryptionService.DecryptAsync(rawStorageStream, keyId, ct);
            }

            using var memoryStream = new MemoryStream();
            await plainStream.CopyToAsync(memoryStream, ct);
            imageBytes = memoryStream.ToArray();
            memoryStream.Position = 0;

            // 2b. Step 2: OpenCV Image Preprocessing (Quality Gatekeeper + Enhancement)
            var preprocessor = scope.ServiceProvider.GetService<IImagePreprocessor>();
            if (preprocessor is not null && !uploadedEvent.Filename.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var prepStream = new MemoryStream(imageBytes);
                    var prepResult = await preprocessor.ProcessImageAsync(prepStream, uploadedEvent.Filename, ct);
                    if (prepResult.EnhancedImageBytes.Length > 0)
                    {
                        imageBytes = prepResult.EnhancedImageBytes;
                        Logger.Information("Step 2 OpenCV Preprocessing applied for document {DocumentId} (Score: {Score}, Passed: {Passed})",
                            uploadedEvent.DocumentId, prepResult.ValidationReport.QualityScore, prepResult.IsPassedGatekeeper);
                    }
                }
                catch (Exception prepEx)
                {
                    Logger.Warning(prepEx, "Step 2 Image Preprocessing failed for document {DocumentId}, falling back to raw image bytes.", uploadedEvent.DocumentId);
                }
            }

            // 3. Perform Step 3: Multilingual OCR Engine
            using var ocrStream = new MemoryStream(imageBytes);
            ocrResult = await ocrProcessingService.PerformOcrAsync(
                uploadedEvent.DocumentId, ocrStream, languageHint: "mixed", ct);

            // 4. Persist OCR results to Database (updates documents table & audit logs)
            await ocrResultRepository.SaveOcrResultAsync(uploadedEvent.DocumentId, ocrResult, ct);
            
            Logger.Information("Step 3 OCR processing completed for document {DocumentId} (confidence: {Confidence:P1})",
                uploadedEvent.DocumentId, ocrResult.OverallConfidence);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "OCR processing failed for document {DocumentId}", uploadedEvent.DocumentId);
            // We should abort Step 4 if Step 3 fails because we need extracted text for Gemini
            return;
        }

        // 4. Perform Step 4: AI Classification & Extraction
        if (classifier is not null && aiResultRepository is not null && !string.IsNullOrWhiteSpace(ocrResult.ExtractedText))
        {
            try
            {
                var classificationResult = await classifier.ClassifyAsync(
                    ocrResult.ExtractedText, imageBytes, uploadedEvent.Filename, ct);

                // 5. Persist AI results to Database (updates documents table & tags)
                await aiResultRepository.SaveClassificationAsync(uploadedEvent.DocumentId, classificationResult, ct);

                Logger.Information("Step 4 AI classification completed for document {DocumentId}", uploadedEvent.DocumentId);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "AI classification failed for document {DocumentId}", uploadedEvent.DocumentId);
            }
        }

        // 6. Step 5: Document-Type Dynamic Category Metadata Extraction & Pre-fill
        var metadataExtractor = scope.ServiceProvider.GetService<IDocumentMetadataExtractor>();
        if (metadataExtractor is not null)
        {
            try
            {
                var extractionResult = await metadataExtractor.ExtractAndPersistMetadataAsync(
                    uploadedEvent.DocumentId, uploadedEvent.UploadedBy, null, ct);

                Logger.Information(
                    "Step 5 Dynamic Metadata extraction completed for document {DocumentId}: {Count} fields extracted ({Confidence:F1}%)",
                    uploadedEvent.DocumentId,
                    extractionResult.Fields.Count(f => !string.IsNullOrEmpty(f.Value)),
                    extractionResult.OverallConfidence);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Dynamic Metadata extraction failed for document {DocumentId}", uploadedEvent.DocumentId);
            }
        }

        Logger.Information("Finished processing DocumentUploadedEvent for {DocumentId}", uploadedEvent.DocumentId);
    }
}
