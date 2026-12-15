namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Service contract for object storage (MinIO/S3-compatible) operations.
/// </summary>
public interface IDocumentStorageService
{
    /// <summary>
    /// Uploads a file stream to object storage (flat, legacy) and returns the generated storage key.
    /// </summary>
    Task<string> UploadAsync(Stream fileStream, string filename, string contentType, CancellationToken ct = default);

    /// <summary>
    /// Uploads a file stream into a Zone/Block/Date folder hierarchy and returns the generated storage key.
    /// Folders are created automatically if they do not exist.
    /// </summary>
    Task<string> UploadAsync(Stream fileStream, string filename, string contentType,
        string zoneName, string? blockName, DateTime uploadDate, CancellationToken ct = default);

    /// <summary>
    /// Downloads a file from object storage by its storage key.
    /// Supports both flat keys and nested Zone/Block/Date paths.
    /// </summary>
    Task<Stream> DownloadAsync(string storageKey, CancellationToken ct = default);

    /// <summary>
    /// Deletes a file from object storage by its storage key.
    /// </summary>
    Task<bool> DeleteAsync(string storageKey, CancellationToken ct = default);

    /// <summary>
    /// Generates a pre-signed URL for temporary direct access to a stored file.
    /// </summary>
    Task<string> GeneratePresignedUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct = default);

    /// <summary>
    /// Moves an existing file from its current location to a new storage key path.
    /// Creates destination directories automatically. Returns true if the move succeeded.
    /// </summary>
    Task<bool> MoveAsync(string oldStorageKey, string newStorageKey, CancellationToken ct = default);

    /// <summary>
    /// Checks whether a file exists in object storage at the specified storage key.
    /// </summary>
    Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default);
}
