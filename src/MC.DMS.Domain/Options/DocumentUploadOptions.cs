namespace MC.DMS.Domain.Options;

/// <summary>
/// Configurable options for document uploads and batch limits.
/// </summary>
public sealed class DocumentUploadOptions
{
    public const string SectionName = "DocumentUpload";

    public string[] AllowedExtensions { get; init; } = [".pdf", ".jpg", ".jpeg", ".tif", ".tiff"];
    public int MaxFileSizeMB { get; init; } = 2048;
    public int MaxBatchSizeMB { get; init; } = 4096;
    public int MaxFilesPerBatch { get; init; } = 20;
}

/// <summary>
/// Configurable options for multi-page processing, OCR, and timeouts.
/// </summary>
public sealed class DocumentProcessingOptions
{
    public const string SectionName = "DocumentProcessing";

    public int MaxPdfPages { get; init; } = 500;
    public int MaxTiffFrames { get; init; } = 500;
    public int ProcessingTimeoutSeconds { get; init; } = 300;
}
