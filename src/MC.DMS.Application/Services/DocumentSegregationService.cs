using MC.DMS.Domain.Helpers;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements idempotent bulk segregation of existing uploaded documents into
/// {Zone}/{Block}/{DD__MM__YYYY}/ directories with atomic per-document file move + DB update.
/// </summary>
public sealed class DocumentSegregationService : IDocumentSegregationService
{
    private readonly IDocumentRepository _documentRepository;
    private readonly IDocumentStorageService _storageService;
    private readonly DocumentSegregationStatusTracker _tracker;
    private readonly ILogger<DocumentSegregationService> _logger;

    public DocumentSegregationService(
        IDocumentRepository documentRepository,
        IDocumentStorageService storageService,
        DocumentSegregationStatusTracker tracker,
        ILogger<DocumentSegregationService> logger)
    {
        _documentRepository = documentRepository;
        _storageService = storageService;
        _tracker = tracker;
        _logger = logger;
    }

    public DocumentSegregationStatusDto GetStatus() => _tracker.GetSnapshot();

    public async Task<DocumentSegregationPreviewDto> GetPreviewAsync(CancellationToken ct = default)
    {
        var docs = await _documentRepository.GetDocumentsForFolderMigrationAsync(ct);
        var versions = await _documentRepository.GetDocumentVersionsForMigrationAsync(ct);

        int alreadySegregated = 0;
        int pending = 0;
        var sampleMoves = new List<DocumentSegregationSampleMoveDto>(15);

        foreach (var doc in docs)
        {
            var expectedKey = ComputeTargetStorageKey(doc.ZoneName, doc.BlockName, doc.CreatedAt, doc.StorageKey);
            if (expectedKey is null)
                continue;

            var currentKey = StoragePathHelper.NormalizeStorageKey(doc.StorageKey);
            if (string.Equals(currentKey, expectedKey, StringComparison.OrdinalIgnoreCase))
            {
                alreadySegregated++;
            }
            else
            {
                pending++;
                if (sampleMoves.Count < 15)
                {
                    var istDate = StoragePathHelper.FormatDateFolder(StoragePathHelper.ToIstDateTime(doc.CreatedAt));
                    var displayBlock = StoragePathHelper.NormalizeBlockDisplay(doc.BlockName) ?? "Unblocked";
                    sampleMoves.Add(new DocumentSegregationSampleMoveDto(
                        DocumentId: doc.Id,
                        ZoneName: doc.ZoneName,
                        BlockName: displayBlock,
                        UploadDate: istDate,
                        OldStorageKey: doc.StorageKey,
                        NewStorageKey: expectedKey));
                }
            }
        }

        int versionPending = 0;
        foreach (var ver in versions)
        {
            var expectedVerKey = ComputeTargetStorageKey(ver.ZoneName, ver.BlockName, ver.CreatedAt, ver.StorageKey);
            if (expectedVerKey is null)
                continue;

            var currentVerKey = StoragePathHelper.NormalizeStorageKey(ver.StorageKey);
            if (!string.Equals(currentVerKey, expectedVerKey, StringComparison.OrdinalIgnoreCase))
            {
                versionPending++;
            }
        }

        return new DocumentSegregationPreviewDto(
            TotalDocuments: docs.Count,
            AlreadySegregatedCount: alreadySegregated,
            PendingSegregationCount: pending,
            VersionFilesPendingCount: versionPending,
            SampleMoves: sampleMoves);
    }

    public async Task<DocumentSegregationStatusDto> ExecuteSegregationAsync(
        int triggeredByUserId, CancellationToken ct = default)
    {
        if (!_tracker.TryBegin(triggeredByUserId))
        {
            _logger.LogInformation("Folder segregation requested by user {UserId}, but a job is already running.", triggeredByUserId);
            return _tracker.GetSnapshot();
        }

        try
        {
            _logger.LogInformation("Starting Zone/Block/Date folder segregation triggered by user {UserId}.", triggeredByUserId);

            var docs = await _documentRepository.GetDocumentsForFolderMigrationAsync(ct);
            _tracker.SetTotal(docs.Count);

            foreach (var doc in docs)
            {
                if (ct.IsCancellationRequested)
                {
                    _tracker.Fail("Segregation job was cancelled before completion.");
                    return _tracker.GetSnapshot();
                }

                var expectedKey = ComputeTargetStorageKey(doc.ZoneName, doc.BlockName, doc.CreatedAt, doc.StorageKey);
                if (expectedKey is null)
                {
                    _tracker.RecordMissing(doc.Id, doc.StorageKey, string.Empty, "Invalid or empty filename in storage key.");
                    continue;
                }

                var currentKey = StoragePathHelper.NormalizeStorageKey(doc.StorageKey);
                if (string.Equals(currentKey, expectedKey, StringComparison.OrdinalIgnoreCase))
                {
                    _tracker.RecordSkipped();
                    continue;
                }

                try
                {
                    // 1. Move physical file into Zone/Block/Date folder (idempotent if already at destination)
                    var moved = await _storageService.MoveAsync(doc.StorageKey, expectedKey, ct);
                    if (!moved)
                    {
                        _tracker.RecordMissing(
                            doc.Id,
                            doc.StorageKey,
                            expectedKey,
                            "Physical file was not found on storage disk.");
                        continue;
                    }

                    // 2. Update sStorageKey & sFilePath in DB immediately so DB and disk stay in sync
                    var updated = await _documentRepository.UpdateStoragePathAsync(doc.Id, expectedKey, ct);
                    if (!updated)
                    {
                        _tracker.RecordError(
                            doc.Id,
                            doc.StorageKey,
                            expectedKey,
                            "File moved on disk, but database row update returned 0 affected rows.");
                        continue;
                    }

                    _tracker.RecordMigrated();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error migrating document {DocumentId} from '{OldKey}' to '{NewKey}'",
                        doc.Id, doc.StorageKey, expectedKey);
                    _tracker.RecordError(doc.Id, doc.StorageKey, expectedKey, ex.Message);
                }
            }

            // Also migrate historical document version files if present
            var versions = await _documentRepository.GetDocumentVersionsForMigrationAsync(ct);
            foreach (var ver in versions)
            {
                if (ct.IsCancellationRequested)
                    break;

                var expectedVerKey = ComputeTargetStorageKey(ver.ZoneName, ver.BlockName, ver.CreatedAt, ver.StorageKey);
                if (expectedVerKey is null)
                    continue;

                var currentVerKey = StoragePathHelper.NormalizeStorageKey(ver.StorageKey);
                if (string.Equals(currentVerKey, expectedVerKey, StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    var moved = await _storageService.MoveAsync(ver.StorageKey, expectedVerKey, ct);
                    if (moved)
                    {
                        await _documentRepository.UpdateVersionStoragePathAsync(ver.VersionId, expectedVerKey, ct);
                        _tracker.IncrementVersionMigrated();
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Non-fatal error migrating version {VersionId} of document {DocumentId}",
                        ver.VersionId, ver.DocumentId);
                }
            }

            var snapshot = _tracker.GetSnapshot();
            var summary = $"Folder segregation finished: {snapshot.MigratedCount} migrated, " +
                          $"{snapshot.SkippedCount} already segregated, " +
                          $"{snapshot.MissingFilesCount} missing files, " +
                          $"{snapshot.ErrorCount} errors" +
                          (snapshot.VersionFilesMigratedCount > 0
                              ? $", {snapshot.VersionFilesMigratedCount} archived versions moved."
                              : ".");

            _tracker.Complete(summary);
            _logger.LogInformation(summary);
            return _tracker.GetSnapshot();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fatal error during folder segregation job.");
            _tracker.Fail($"Segregation failed: {ex.Message}");
            return _tracker.GetSnapshot();
        }
    }

    private static string? ComputeTargetStorageKey(
        string zoneName, string blockName, DateTimeOffset createdAt, string currentStorageKey)
    {
        if (string.IsNullOrWhiteSpace(currentStorageKey))
            return null;

        var fileNamePart = Path.GetFileName(currentStorageKey.Trim().Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(fileNamePart))
            return null;

        var istDate = StoragePathHelper.ToIstDateTime(createdAt);
        return StoragePathHelper.BuildStorageKey(zoneName, blockName, istDate, fileNamePart);
    }
}
