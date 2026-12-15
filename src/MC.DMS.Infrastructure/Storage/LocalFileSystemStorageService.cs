using MC.DMS.Domain.Helpers;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MC.DMS.Infrastructure.Storage;

/// <summary>
/// Local file system implementation of IDocumentStorageService.
/// Handles object upload, download, deletion, and migration directly to the local disk.
/// Supports both flat storage (legacy) and Zone/Block/Date folder hierarchy.
/// </summary>
public sealed class LocalFileSystemStorageService : IDocumentStorageService
{
    private readonly string _basePath;
    private readonly ILogger<LocalFileSystemStorageService> _logger;
    private readonly string _baseUrl;

    public LocalFileSystemStorageService(IConfiguration configuration, ILogger<LocalFileSystemStorageService> logger)
    {
        _logger = logger;

        var configuredPath = configuration["Storage:LocalPath"] ?? "Uploads";
        // Resolve absolute path based on the current directory (which is typically the API project directory)
        _basePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), configuredPath));

        // This is a naive base URL for local development. In production this would be read from configuration.
        _baseUrl = "https://localhost:7265/static/uploads";

        if (!Directory.Exists(_basePath))
        {
            Directory.CreateDirectory(_basePath);
            _logger.LogInformation("Created local storage directory at {BasePath}", _basePath);
        }
    }

    /// <summary>
    /// Legacy flat upload — saves file directly into the base Uploads/ directory.
    /// </summary>
    public async Task<string> UploadAsync(Stream fileStream, string filename, string contentType, CancellationToken ct = default)
    {
        // Sanitize the filename to prevent path traversal
        var sanitizedFilename = Path.GetFileName(filename);
        var storageKey = $"{Guid.NewGuid():N}_{sanitizedFilename}";
        var filePath = Path.Combine(_basePath, storageKey);

        _logger.LogInformation("Uploading file locally to {FilePath}", filePath);

        await using var file = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, true);
        await fileStream.CopyToAsync(file, ct);

        return storageKey;
    }

    /// <summary>
    /// Folder-aware upload — saves file into Uploads/{Zone}/{Block}/{DD__MM__YYYY}/ hierarchy.
    /// Creates subdirectories automatically if they do not exist.
    /// </summary>
    public async Task<string> UploadAsync(Stream fileStream, string filename, string contentType,
        string zoneName, string? blockName, DateTime uploadDate, CancellationToken ct = default)
    {
        var relativeFolder = StoragePathHelper.BuildRelativeFolderPath(zoneName, blockName, uploadDate);
        var absoluteDir = Path.Combine(_basePath, relativeFolder.Replace('/', Path.DirectorySeparatorChar));

        // Auto-create folder hierarchy whenever a new file is uploaded
        if (!Directory.Exists(absoluteDir))
        {
            Directory.CreateDirectory(absoluteDir);
            _logger.LogInformation("Created folder hierarchy at {DirectoryPath}", absoluteDir);
        }

        var sanitizedFilename = Path.GetFileName(filename);
        var storageKey = $"{relativeFolder}/{Guid.NewGuid():N}_{sanitizedFilename}";
        var filePath = Path.Combine(_basePath, storageKey.Replace('/', Path.DirectorySeparatorChar));

        _logger.LogInformation("Uploading file to segregated path {FilePath}", filePath);

        await using var file = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, true);
        await fileStream.CopyToAsync(file, ct);

        return storageKey;
    }

    public Task<Stream> DownloadAsync(string storageKey, CancellationToken ct = default)
    {
        var foundPath = ResolveExistingFilePath(storageKey);

        if (foundPath is null)
        {
            _logger.LogWarning("File not found at local path for storageKey {StorageKey}.", storageKey);
            throw new FileNotFoundException($"The file '{storageKey}' does not exist in local storage.");
        }

        // Return a read-only stream
        Stream stream = new FileStream(foundPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        return Task.FromResult(stream);
    }

    public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
    {
        var foundPath = ResolveExistingFilePath(storageKey);
        return Task.FromResult(foundPath is not null);
    }

    public Task<bool> DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        var filePath = ResolveExistingFilePath(storageKey);
        if (filePath is not null)
        {
            File.Delete(filePath);
            _logger.LogInformation("Deleted local file {FilePath}", filePath);
            return Task.FromResult(true);
        }

        _logger.LogWarning("Attempted to delete non-existent local file for key {StorageKey}", storageKey);
        return Task.FromResult(false);
    }

    public Task<string> GeneratePresignedUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct = default)
    {
        // For local development, we just return the static URL.
        // Note: This relies on UseStaticFiles being configured in Program.cs
        var normalized = StoragePathHelper.NormalizeStorageKey(storageKey);
        var url = $"{_baseUrl}/{normalized}";
        return Task.FromResult(url);
    }

    /// <summary>
    /// Moves a file from one storage key path to another.
    /// Creates destination directories automatically and is idempotent.
    /// </summary>
    public Task<bool> MoveAsync(string oldStorageKey, string newStorageKey, CancellationToken ct = default)
    {
        var normalizedNew = StoragePathHelper.NormalizeStorageKey(newStorageKey);
        var destPath = Path.GetFullPath(Path.Combine(_basePath, normalizedNew.Replace('/', Path.DirectorySeparatorChar)));

        // Guard against path traversal outside _basePath
        if (!destPath.StartsWith(_basePath, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Rejected move outside storage base path: {NewStorageKey}", newStorageKey);
            return Task.FromResult(false);
        }

        // Fast-path: if destination already exists, migration is already done for this file
        if (File.Exists(destPath))
        {
            _logger.LogDebug("Destination file already exists at {DestPath}; treating move as already completed.", destPath);
            return Task.FromResult(true);
        }

        var sourcePath = ResolveExistingFilePath(oldStorageKey);
        if (sourcePath is null)
        {
            _logger.LogWarning("Cannot move file — source not found for key {StorageKey}.", oldStorageKey);
            return Task.FromResult(false);
        }

        var sourceFull = Path.GetFullPath(sourcePath);
        if (string.Equals(sourceFull, destPath, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(true);
        }

        var destDir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
        {
            Directory.CreateDirectory(destDir);
        }

        File.Move(sourceFull, destPath);
        _logger.LogInformation("Moved file from {Source} to {Destination}", sourceFull, destPath);
        return Task.FromResult(true);
    }

    // ─── Private Helpers ────────────────────────────────────────────────────────

    private string? ResolveExistingFilePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return null;

        var normalized = storageKey.Trim();
        var osRelative = normalized.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var strippedUploads = StoragePathHelper.NormalizeStorageKey(normalized).Replace('/', Path.DirectorySeparatorChar);
        var fileNameOnly = Path.GetFileName(osRelative);

        var candidates = new List<string>
        {
            Path.Combine(_basePath, strippedUploads),
            Path.Combine(_basePath, osRelative),
            Path.Combine(_basePath, fileNameOnly),
            Path.Combine(Directory.GetCurrentDirectory(), osRelative),
            Path.Combine(Directory.GetCurrentDirectory(), osRelative.TrimStart(Path.DirectorySeparatorChar))
        };

        return candidates.FirstOrDefault(File.Exists);
    }
}
