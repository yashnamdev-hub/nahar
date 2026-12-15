using Nest;

namespace MC.DMS.Infrastructure.Search;

/// <summary>
/// ElasticSearch index model representing a document for full-text search.
/// Maps to the "mc_dms_documents" index with ICU analysis for Gurmukhi/Punjabi support.
/// </summary>
[ElasticsearchType(IdProperty = nameof(Id))]
public sealed class DocumentSearchModel
{
    /// <summary>
    /// Unique document identifier (same as PostgreSQL documents.id).
    /// </summary>
    [Keyword]
    public int Id { get; set; }

    /// <summary>
    /// Document title in English.
    /// </summary>
    [Text(Analyzer = "standard")]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Document title in Punjabi (Gurmukhi script).
    /// Uses ICU analyzer for proper tokenization.
    /// </summary>
    [Text(Analyzer = "icu_analyzer")]
    public string? TitlePa { get; set; }

    /// <summary>
    /// Original filename.
    /// </summary>
    [Text(Analyzer = "standard")]
    public string Filename { get; set; } = string.Empty;

    /// <summary>
    /// File extension (e.g., pdf, docx, jpg).
    /// </summary>
    [Keyword]
    public string? FileExtension { get; set; }

    /// <summary>
    /// OCR-extracted or manually entered text content.
    /// Analyzed with both standard and ICU analyzers for bilingual search.
    /// </summary>
    [Text(Analyzer = "standard")]
    public string? ExtractedText { get; set; }

    /// <summary>
    /// Category name for filtering.
    /// </summary>
    [Keyword]
    public string? Category { get; set; }

    /// <summary>
    /// Category ID for filter queries.
    /// </summary>
    [Keyword]
    public Guid? CategoryId { get; set; }

    /// <summary>
    /// Current document status (PendingReview, Active, Archived, Trashed).
    /// </summary>
    [Keyword]
    public string? Status { get; set; }

    /// <summary>
    /// Department ID the document belongs to.
    /// </summary>
    [Keyword]
    public int DepartmentId { get; set; }

    /// <summary>
    /// Zone ID the document is associated with.
    /// </summary>
    [Keyword]
    public int ZoneId { get; set; }

    /// <summary>
    /// Ward ID (optional).
    /// </summary>
    [Keyword]
    public Guid? WardId { get; set; }

    /// <summary>
    /// Tags associated with the document.
    /// </summary>
    [Keyword]
    public IList<string> Tags { get; set; } = new List<string>();

    /// <summary>
    /// Username or ID of the uploader.
    /// </summary>
    [Keyword]
    public string? UploadedBy { get; set; }

    /// <summary>
    /// MIME type for file type filtering.
    /// </summary>
    [Keyword]
    public string? MimeType { get; set; }

    /// <summary>
    /// File size in bytes.
    /// </summary>
    [Number(NumberType.Long)]
    public long FileSizeBytes { get; set; }

    /// <summary>
    /// Document creation timestamp.
    /// </summary>
    [Date(Format = "strict_date_optional_time||epoch_millis")]
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Last modification timestamp.
    /// </summary>
    [Date(Format = "strict_date_optional_time||epoch_millis")]
    public DateTime? UpdatedAt { get; set; }
}
