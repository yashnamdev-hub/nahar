namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Service contract for file encryption and decryption at rest.
/// </summary>
public interface IEncryptionService
{
    /// <summary>
    /// Encrypts the given data stream and returns the encrypted bytes along with the encryption key identifier.
    /// </summary>
    Task<EncryptionResult> EncryptAsync(Stream plainStream, CancellationToken ct = default);

    /// <summary>
    /// Decrypts the given encrypted data stream using the specified key identifier.
    /// </summary>
    Task<Stream> DecryptAsync(Stream encryptedStream, string encryptionKeyId, CancellationToken ct = default);
}

/// <summary>
/// Result of an encryption operation containing the encrypted data and its key reference.
/// </summary>
public sealed record EncryptionResult(Stream EncryptedStream, string EncryptionKeyId);
