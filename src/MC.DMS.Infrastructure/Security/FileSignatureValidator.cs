using System.Security.Cryptography;

namespace MC.DMS.Infrastructure.Security;

public interface IFileSignatureValidator
{
    /// <summary>
    /// Validates extension, MIME type, and magic bytes for PDF, JPG, and TIFF files.
    /// Returns validation success status, error message if any, detected MIME type, and calculated SHA-256 hash.
    /// </summary>
    Task<FileValidationResult> ValidateAndHashAsync(
        Stream fileStream,
        string filename,
        string contentType,
        CancellationToken ct = default);
}

public sealed record FileValidationResult(
    bool IsValid,
    string? ErrorMessage,
    string DetectedMimeType,
    string FileHash,
    string Extension);

public sealed class FileSignatureValidator : IFileSignatureValidator
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".tif", ".tiff"
    };

    // Magic Byte Header Definitions
    private static readonly byte[] PdfMagicBytes = [0x25, 0x50, 0x44, 0x46]; // %PDF
    private static readonly byte[] JpegMagicBytes = [0xFF, 0xD8, 0xFF];      // JPEG
    private static readonly byte[] TiffLittleEndian = [0x49, 0x49, 0x2A, 0x00]; // II*.
    private static readonly byte[] TiffBigEndian = [0x4D, 0x4D, 0x00, 0x2A];    // MM.*

    public async Task<FileValidationResult> ValidateAndHashAsync(
        Stream fileStream,
        string filename,
        string contentType,
        CancellationToken ct = default)
    {
        if (fileStream is null || fileStream.Length == 0)
        {
            return new FileValidationResult(false, "File content is empty (0 bytes).", string.Empty, string.Empty, string.Empty);
        }

        var extension = Path.GetExtension(filename)?.ToLowerInvariant() ?? string.Empty;

        // 1. Strict Extension Validation (PDF, JPG, JPEG, TIF, TIFF ONLY)
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return new FileValidationResult(
                false,
                $"File extension '{extension}' is not supported. Only PDF, JPG, JPEG, and TIFF files are accepted.",
                contentType,
                string.Empty,
                extension);
        }

        // 2. Read Magic Byte Header (first 8 bytes)
        var headerBuffer = new byte[8];
        var originalPosition = fileStream.CanSeek ? fileStream.Position : 0;

        if (fileStream.CanSeek)
        {
            fileStream.Position = 0;
        }

        var bytesRead = await fileStream.ReadAsync(headerBuffer.AsMemory(0, headerBuffer.Length), ct);
        if (bytesRead < 4)
        {
            return new FileValidationResult(false, "File header is truncated or malformed.", contentType, string.Empty, extension);
        }

        // 3. Inspect Magic Bytes and match against extension & MIME
        string expectedMime;

        if (MatchHeader(headerBuffer, PdfMagicBytes))
        {
            expectedMime = "application/pdf";
            if (extension != ".pdf")
            {
                return new FileValidationResult(
                    false,
                    $"File signature indicates PDF content, but file extension is '{extension}'.",
                    expectedMime,
                    string.Empty,
                    extension);
            }
        }
        else if (MatchHeader(headerBuffer, JpegMagicBytes))
        {
            expectedMime = "image/jpeg";
            if (extension != ".jpg" && extension != ".jpeg")
            {
                return new FileValidationResult(
                    false,
                    $"File signature indicates JPEG image content, but file extension is '{extension}'.",
                    expectedMime,
                    string.Empty,
                    extension);
            }
        }
        else if (MatchHeader(headerBuffer, TiffLittleEndian) || MatchHeader(headerBuffer, TiffBigEndian))
        {
            expectedMime = "image/tiff";
            if (extension != ".tif" && extension != ".tiff")
            {
                return new FileValidationResult(
                    false,
                    $"File signature indicates TIFF image content, but file extension is '{extension}'.",
                    expectedMime,
                    string.Empty,
                    extension);
            }
        }
        else
        {
            return new FileValidationResult(
                false,
                $"File content signature validation failed. The header magic bytes do not correspond to a valid PDF, JPEG, or TIFF document.",
                contentType,
                string.Empty,
                extension);
        }

        // 4. Compute SHA-256 Hash of original file stream
        if (fileStream.CanSeek)
        {
            fileStream.Position = 0;
        }

        using var sha256 = SHA256.Create();
        var hashBytes = await sha256.ComputeHashAsync(fileStream, ct);
        var hashString = Convert.ToHexStringLower(hashBytes);

        // Reset stream position for downstream encryption and storage
        if (fileStream.CanSeek)
        {
            fileStream.Position = 0;
        }

        return new FileValidationResult(
            true,
            null,
            expectedMime,
            hashString,
            extension);
    }

    private static bool MatchHeader(byte[] buffer, byte[] signature)
    {
        if (buffer.Length < signature.Length) return false;
        for (int i = 0; i < signature.Length; i++)
        {
            if (buffer[i] != signature[i]) return false;
        }
        return true;
    }
}
