using MC.DMS.Domain.Helpers;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Minio;
using Minio.DataModel.Args;
using Serilog;

namespace MC.DMS.Infrastructure.Storage;

/// <summary>
/// MinIO-backed implementation of IDocumentStorageService.
/// Handles object upload, download, deletion, and pre-signed URL generation.
/// Bucket is created on first use with private access policy.
/// </summary>
public sealed class MinioStorageService : IDocumentStorageService
{
    private readonly IMinioClient _minioClient;
    private readonly string _bucketName;
    private readonly ILogger _logger;
    private bool _bucketEnsured;
    private readonly SemaphoreSlim _bucketLock = new(1, 1);

    public MinioStorageService(IConfiguration configuration, ILogger logger)
    {
        var endpoint = configuration["MinIO:Endpoint"]
            ?? throw new InvalidOperationException("MinIO:Endpoint configuration is required.");
        var accessKey = configuration["MinIO:AccessKey"]
            ?? throw new InvalidOperationException("MinIO:AccessKey configuration is required.");
        var secretKey = configuration["MinIO:SecretKey"]
            ?? throw new InvalidOperationException("MinIO:SecretKey configuration is required.");
        _bucketName = configuration["MinIO:BucketName"]
            ?? throw new InvalidOperationException("MinIO:BucketName configuration is required.");

        var useSsl = bool.TryParse(configuration["MinIO:UseSSL"], out var ssl) && ssl;

        var clientBuilder = new MinioClient()
            .WithEndpoint(endpoint)
            .WithCredentials(accessKey, secretKey);

        if (useSsl)
        {
            clientBuilder = clientBuilder.WithSSL();
        }

        _minioClient = clientBuilder.Build();
        _logger = logger;
    }

    /// <summary>
    /// Ensures the configured bucket exists. Creates it with private policy if it does not.
    /// </summary>
    private async Task EnsureBucketExistsAsync(CancellationToken ct)
    {
        if (_bucketEnsured) return;

        await _bucketLock.WaitAsync(ct);
        try
        {
            if (_bucketEnsured) return;

            var exists = await _minioClient.BucketExistsAsync(
                new BucketExistsArgs().WithBucket(_bucketName), ct);

            if (!exists)
            {
                await _minioClient.MakeBucketAsync(
                    new MakeBucketArgs().WithBucket(_bucketName), ct);

                _logger.Information("Created MinIO bucket '{BucketName}' with private policy", _bucketName);
            }

            _bucketEnsured = true;
        }
        finally
        {
            _bucketLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<string> UploadAsync(Stream fileStream, string filename, string contentType, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        // Generate a unique storage key: year/month/guid/original-filename
        var now = DateTime.UtcNow;
        var storageKey = $"{now:yyyy}/{now:MM}/{Guid.NewGuid():N}/{filename}";

        await _minioClient.PutObjectAsync(new PutObjectArgs()
            .WithBucket(_bucketName)
            .WithObject(storageKey)
            .WithStreamData(fileStream)
            .WithObjectSize(fileStream.Length)
            .WithContentType(contentType), ct);

        _logger.Information("Uploaded object '{StorageKey}' to bucket '{BucketName}' ({Size} bytes)",
            storageKey, _bucketName, fileStream.Length);

        return storageKey;
    }

    /// <inheritdoc />
    public async Task<string> UploadAsync(Stream fileStream, string filename, string contentType,
        string zoneName, string? blockName, DateTime uploadDate, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        var sanitizedFilename = Path.GetFileName(filename);
        var storageKey = StoragePathHelper.BuildStorageKey(zoneName, blockName, uploadDate, $"{Guid.NewGuid():N}_{sanitizedFilename}");

        await _minioClient.PutObjectAsync(new PutObjectArgs()
            .WithBucket(_bucketName)
            .WithObject(storageKey)
            .WithStreamData(fileStream)
            .WithObjectSize(fileStream.Length)
            .WithContentType(contentType), ct);

        _logger.Information("Uploaded segregated object '{StorageKey}' to bucket '{BucketName}' ({Size} bytes)",
            storageKey, _bucketName, fileStream.Length);

        return storageKey;
    }

    /// <inheritdoc />
    public async Task<bool> MoveAsync(string oldStorageKey, string newStorageKey, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        if (string.Equals(oldStorageKey, newStorageKey, StringComparison.OrdinalIgnoreCase))
            return true;

        try
        {
            if (await ExistsAsync(newStorageKey, ct))
                return true;

            if (!await ExistsAsync(oldStorageKey, ct))
                return false;

            await _minioClient.CopyObjectAsync(new CopyObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(newStorageKey)
                .WithCopyObjectSource(new CopySourceObjectArgs()
                    .WithBucket(_bucketName)
                    .WithObject(oldStorageKey)), ct);

            await _minioClient.RemoveObjectAsync(new RemoveObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(oldStorageKey), ct);

            _logger.Information("Moved MinIO object from '{OldKey}' to '{NewKey}'", oldStorageKey, newStorageKey);
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to move MinIO object from '{OldKey}' to '{NewKey}'", oldStorageKey, newStorageKey);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);
        try
        {
            await _minioClient.StatObjectAsync(new StatObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(storageKey), ct);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<Stream> DownloadAsync(string storageKey, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        // Buffer into temporary file with DeleteOnClose so downloads up to 2 GB never exhaust server RAM
        var tempPath = Path.Combine(Path.GetTempPath(), $"mcdms_minio_{Guid.NewGuid():N}.tmp");
        var tempFileStream = new FileStream(tempPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);

        await _minioClient.GetObjectAsync(new GetObjectArgs()
            .WithBucket(_bucketName)
            .WithObject(storageKey)
            .WithCallbackStream(stream => stream.CopyTo(tempFileStream)), ct);

        tempFileStream.Position = 0;
        return tempFileStream;
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        try
        {
            await _minioClient.RemoveObjectAsync(new RemoveObjectArgs()
                .WithBucket(_bucketName)
                .WithObject(storageKey), ct);

            _logger.Information("Deleted object '{StorageKey}' from bucket '{BucketName}'",
                storageKey, _bucketName);

            return true;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to delete object '{StorageKey}' from bucket '{BucketName}'",
                storageKey, _bucketName);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<string> GeneratePresignedUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        var url = await _minioClient.PresignedGetObjectAsync(new PresignedGetObjectArgs()
            .WithBucket(_bucketName)
            .WithObject(storageKey)
            .WithExpiry((int)expiry.TotalSeconds));

        _logger.Information(
            "Generated pre-signed URL for '{StorageKey}' with expiry {ExpirySeconds}s",
            storageKey, (int)expiry.TotalSeconds);

        return url;
    }
}
