using System.Security.Cryptography;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;

namespace MC.DMS.Infrastructure.Security;

/// <summary>
/// AES-256-GCM authenticated encryption service with key rotation support.
/// Keys are stored in configuration section "Encryption:Keys" as a dictionary of keyId → base64-encoded 256-bit key.
/// The active key used for new encryptions is specified by "Encryption:ActiveKeyId".
/// Encrypted output format: [12-byte nonce][16-byte auth tag][ciphertext]
/// </summary>
public sealed class AesEncryptionService : IEncryptionService
{
    private const int NonceSizeBytes = 12; // AES-GCM standard nonce size
    private const int TagSizeBytes = 16;   // AES-GCM standard tag size (128 bits)
    private const int KeySizeBytes = 32;   // AES-256 = 256 bits = 32 bytes

    private readonly IConfiguration _configuration;

    public AesEncryptionService(IConfiguration configuration)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    private const int ChunkSizeBytes = 2 * 1024 * 1024; // 2 MB streaming chunk
    private static readonly byte[] ChunkedMagicBytes = "MCENC2"u8.ToArray();

    /// <inheritdoc />
    public async Task<EncryptionResult> EncryptAsync(Stream plainStream, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plainStream);

        var activeKeyId = _configuration["Encryption:ActiveKeyId"]
            ?? throw new InvalidOperationException("Encryption:ActiveKeyId is not configured.");

        var key = GetKey(activeKeyId);

        long? estimatedPlainSize = plainStream.CanSeek ? plainStream.Length : null;
        var outputStream = CreateBufferedStream(estimatedPlainSize);

        try
        {
            // Write magic header for chunked AES-GCM v2
            await outputStream.WriteAsync(ChunkedMagicBytes, ct);

            using var aesGcm = new AesGcm(key, TagSizeBytes);
            var buffer = new byte[ChunkSizeBytes];

            while (true)
            {
                var totalRead = 0;
                while (totalRead < buffer.Length)
                {
                    var read = await plainStream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), ct);
                    if (read == 0) break;
                    totalRead += read;
                }

                if (totalRead == 0) break;

                var nonce = new byte[NonceSizeBytes];
                RandomNumberGenerator.Fill(nonce);

                var ciphertext = new byte[totalRead];
                var tag = new byte[TagSizeBytes];

                aesGcm.Encrypt(nonce, buffer.AsSpan(0, totalRead), ciphertext, tag);

                // Write chunk header: [length (4 bytes)][nonce (12 bytes)][tag (16 bytes)][ciphertext]
                var lenBytes = BitConverter.GetBytes(totalRead);
                await outputStream.WriteAsync(lenBytes, ct);
                await outputStream.WriteAsync(nonce, ct);
                await outputStream.WriteAsync(tag, ct);
                await outputStream.WriteAsync(ciphertext, ct);
            }

            outputStream.Position = 0;
            return new EncryptionResult(outputStream, activeKeyId);
        }
        catch
        {
            await outputStream.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<Stream> DecryptAsync(Stream encryptedStream, string encryptionKeyId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(encryptedStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptionKeyId);

        var key = GetKey(encryptionKeyId);

        // Check if stream starts with MCENC2 magic bytes
        var magicBuffer = new byte[ChunkedMagicBytes.Length];
        var magicRead = await encryptedStream.ReadAsync(magicBuffer.AsMemory(0, magicBuffer.Length), ct);

        if (magicRead == ChunkedMagicBytes.Length && magicBuffer.SequenceEqual(ChunkedMagicBytes))
        {
            // Decrypt chunked stream
            long? estimatedEncSize = encryptedStream.CanSeek ? encryptedStream.Length : null;
            var outputStream = CreateBufferedStream(estimatedEncSize);

            try
            {
                using var aesGcm = new AesGcm(key, TagSizeBytes);
                var headerBuffer = new byte[4 + NonceSizeBytes + TagSizeBytes];

                while (true)
                {
                    var headerRead = await ReadExactAsync(encryptedStream, headerBuffer, ct);
                    if (headerRead == 0) break;

                    if (headerRead < headerBuffer.Length)
                    {
                        throw new CryptographicException("Truncated chunk header in encrypted file.");
                    }

                    var chunkLen = BitConverter.ToInt32(headerBuffer, 0);
                    if (chunkLen <= 0 || chunkLen > ChunkSizeBytes * 2)
                    {
                        throw new CryptographicException($"Invalid chunk size {chunkLen} in encrypted stream.");
                    }

                    var ciphertext = new byte[chunkLen];
                    var cipherRead = await ReadExactAsync(encryptedStream, ciphertext, ct);
                    if (cipherRead < chunkLen)
                    {
                        throw new CryptographicException("Truncated ciphertext in encrypted chunk.");
                    }

                    var plainChunk = new byte[chunkLen];
                    aesGcm.Decrypt(headerBuffer.AsSpan(4, NonceSizeBytes), ciphertext, headerBuffer.AsSpan(4 + NonceSizeBytes, TagSizeBytes), plainChunk);

                    await outputStream.WriteAsync(plainChunk, ct);
                }

                outputStream.Position = 0;
                return outputStream;
            }
            catch
            {
                await outputStream.DisposeAsync();
                throw;
            }
        }

        // Fallback for legacy single-block encrypted files
        if (encryptedStream.CanSeek)
        {
            encryptedStream.Position = 0;
        }

        using var encryptedMs = new MemoryStream();
        if (!encryptedStream.CanSeek)
        {
            await encryptedMs.WriteAsync(magicBuffer.AsMemory(0, magicRead), ct);
        }
        await encryptedStream.CopyToAsync(encryptedMs, ct);
        var encryptedData = encryptedMs.ToArray();

        if (encryptedData.Length < NonceSizeBytes + TagSizeBytes)
        {
            throw new CryptographicException("Encrypted data is too short to contain a valid AES-GCM payload.");
        }

        var legacyNonce = encryptedData.AsSpan(0, NonceSizeBytes);
        var legacyTag = encryptedData.AsSpan(NonceSizeBytes, TagSizeBytes);
        var legacyCiphertext = encryptedData.AsSpan(NonceSizeBytes + TagSizeBytes);

        var plaintext = new byte[legacyCiphertext.Length];
        using (var aesGcm = new AesGcm(key, TagSizeBytes))
        {
            aesGcm.Decrypt(legacyNonce, legacyCiphertext, legacyTag, plaintext);
        }

        var resultStream = new MemoryStream(plaintext);
        resultStream.Position = 0;
        return resultStream;
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), ct);
            if (read == 0) break;
            totalRead += read;
        }
        return totalRead;
    }

    private static Stream CreateBufferedStream(long? estimatedSize)
    {
        // For files <= 16 MB, use in-memory stream for maximum speed
        if (estimatedSize.HasValue && estimatedSize.Value <= 16 * 1024 * 1024)
        {
            return new MemoryStream();
        }

        // For large files (> 16 MB up to 2 GB), back by a temporary file with DeleteOnClose
        var tempPath = Path.Combine(Path.GetTempPath(), $"mcdms_enc_{Guid.NewGuid():N}.tmp");
        return new FileStream(tempPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
    }

    /// <summary>
    /// Retrieves the encryption key for the given key ID from configuration.
    /// </summary>
    private byte[] GetKey(string keyId)
    {
        var base64Key = _configuration[$"Encryption:Keys:{keyId}"];

        if (string.IsNullOrWhiteSpace(base64Key))
        {
            throw new InvalidOperationException(
                $"Encryption key '{keyId}' not found in configuration section 'Encryption:Keys'.");
        }

        var key = Convert.FromBase64String(base64Key);

        if (key.Length != KeySizeBytes)
        {
            throw new InvalidOperationException(
                $"Encryption key '{keyId}' must be exactly {KeySizeBytes} bytes (256 bits). Got {key.Length} bytes.");
        }

        return key;
    }
}
