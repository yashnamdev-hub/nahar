namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for previewing and executing Zone/Block/Date folder segregation
/// across existing documents in the live DMS repository.
/// </summary>
public interface IDocumentSegregationService
{
    /// <summary>
    /// Inspects active documents in the database and previews how many files need to be moved
    /// into Zone/Block/DD__MM__YYYY folders without modifying files or database rows.
    /// </summary>
    Task<DocumentSegregationPreviewDto> GetPreviewAsync(CancellationToken ct = default);

    /// <summary>
    /// Returns the live or most recent segregation execution status.
    /// </summary>
    DocumentSegregationStatusDto GetStatus();

    /// <summary>
    /// Executes idempotent folder segregation for all existing documents and document versions.
    /// Safe to run multiple times; already-segregated files are skipped.
    /// </summary>
    Task<DocumentSegregationStatusDto> ExecuteSegregationAsync(int triggeredByUserId, CancellationToken ct = default);
}

public sealed record DocumentSegregationSampleMoveDto(
    int DocumentId,
    string ZoneName,
    string BlockName,
    string UploadDate,
    string OldStorageKey,
    string NewStorageKey);

public sealed record DocumentSegregationPreviewDto(
    int TotalDocuments,
    int AlreadySegregatedCount,
    int PendingSegregationCount,
    int VersionFilesPendingCount,
    IReadOnlyList<DocumentSegregationSampleMoveDto> SampleMoves);

public sealed record DocumentSegregationIssueDto(
    int DocumentId,
    string OldStorageKey,
    string TargetStorageKey,
    string Reason);

public sealed record DocumentSegregationStatusDto
{
    public string State { get; init; } = "Idle"; // Idle, Running, Completed, Failed
    public int TotalDocuments { get; init; }
    public int ProcessedCount { get; init; }
    public int MigratedCount { get; init; }
    public int SkippedCount { get; init; }
    public int MissingFilesCount { get; init; }
    public int ErrorCount { get; init; }
    public int VersionFilesMigratedCount { get; init; }
    public double PercentComplete => TotalDocuments > 0
        ? Math.Round((double)ProcessedCount * 100.0 / TotalDocuments, 1)
        : (State == "Completed" ? 100.0 : 0.0);
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public int? TriggeredByUserId { get; init; }
    public string? Message { get; init; }
    public IReadOnlyList<DocumentSegregationIssueDto> RecentIssues { get; init; } = Array.Empty<DocumentSegregationIssueDto>();
}
