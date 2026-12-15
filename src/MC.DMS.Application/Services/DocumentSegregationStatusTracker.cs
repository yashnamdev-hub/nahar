namespace MC.DMS.Application.Services;

/// <summary>
/// Thread-safe singleton tracker that coordinates single-flight execution and live progress
/// reporting for the bulk Zone/Category/Date folder segregation job.
/// </summary>
public sealed class DocumentSegregationStatusTracker
{
    private readonly object _gate = new();
    private const int MaxTrackedIssues = 50;

    private string _state = "Idle";
    private int _totalDocuments;
    private int _processedCount;
    private int _migratedCount;
    private int _skippedCount;
    private int _missingFilesCount;
    private int _errorCount;
    private int _versionFilesMigratedCount;
    private DateTimeOffset? _startedAt;
    private DateTimeOffset? _completedAt;
    private int? _triggeredByUserId;
    private string? _message = "Ready to segregate existing documents into Zone/Block/Date folders.";
    private readonly List<DocumentSegregationIssueDto> _issues = new();

    public bool TryBegin(int triggeredByUserId)
    {
        lock (_gate)
        {
            if (_state == "Running")
                return false;

            _state = "Running";
            _totalDocuments = 0;
            _processedCount = 0;
            _migratedCount = 0;
            _skippedCount = 0;
            _missingFilesCount = 0;
            _errorCount = 0;
            _versionFilesMigratedCount = 0;
            _startedAt = DateTimeOffset.UtcNow;
            _completedAt = null;
            _triggeredByUserId = triggeredByUserId;
            _message = "Segregation job started. Loading document inventory...";
            _issues.Clear();
            return true;
        }
    }

    public void SetTotal(int totalDocuments)
    {
        lock (_gate)
        {
            _totalDocuments = totalDocuments;
            _message = totalDocuments == 0
                ? "No active documents found to segregate."
                : $"Processing {totalDocuments} documents into Zone/Block/Date folders...";
        }
    }

    public void RecordMigrated()
    {
        lock (_gate)
        {
            _processedCount++;
            _migratedCount++;
        }
    }

    public void RecordSkipped()
    {
        lock (_gate)
        {
            _processedCount++;
            _skippedCount++;
        }
    }

    public void RecordMissing(int documentId, string oldKey, string targetKey, string reason)
    {
        lock (_gate)
        {
            _processedCount++;
            _missingFilesCount++;
            if (_issues.Count < MaxTrackedIssues)
                _issues.Add(new DocumentSegregationIssueDto(documentId, oldKey, targetKey, reason));
        }
    }

    public void RecordError(int documentId, string oldKey, string targetKey, string reason)
    {
        lock (_gate)
        {
            _processedCount++;
            _errorCount++;
            if (_issues.Count < MaxTrackedIssues)
                _issues.Add(new DocumentSegregationIssueDto(documentId, oldKey, targetKey, reason));
        }
    }

    public void IncrementVersionMigrated()
    {
        lock (_gate)
        {
            _versionFilesMigratedCount++;
        }
    }

    public void Complete(string message)
    {
        lock (_gate)
        {
            _state = "Completed";
            _completedAt = DateTimeOffset.UtcNow;
            _message = message;
        }
    }

    public void Fail(string errorMessage)
    {
        lock (_gate)
        {
            _state = "Failed";
            _completedAt = DateTimeOffset.UtcNow;
            _message = errorMessage;
        }
    }

    public DocumentSegregationStatusDto GetSnapshot()
    {
        lock (_gate)
        {
            return new DocumentSegregationStatusDto
            {
                State = _state,
                TotalDocuments = _totalDocuments,
                ProcessedCount = _processedCount,
                MigratedCount = _migratedCount,
                SkippedCount = _skippedCount,
                MissingFilesCount = _missingFilesCount,
                ErrorCount = _errorCount,
                VersionFilesMigratedCount = _versionFilesMigratedCount,
                StartedAt = _startedAt,
                CompletedAt = _completedAt,
                TriggeredByUserId = _triggeredByUserId,
                Message = _message,
                RecentIssues = _issues.ToArray()
            };
        }
    }
}
