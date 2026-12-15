using MC.DMS.SharedKernel.Pagination;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for login history records.
/// </summary>
public interface ILoginHistoryRepository
{
    Task<int> InsertAsync(
        int userId,
        string? ipAddress,
        bool isSuccessful,
        string? failureReason,
        CancellationToken ct = default);

    Task<bool> RecordLogoutAsync(int loginHistoryId, CancellationToken ct = default);

    Task<PagedResult<LoginHistoryRecord>> GetByUserAsync(
        int userId,
        PaginationParams pagination,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        CancellationToken ct = default);
}

/// <summary>
/// Lightweight login history record returned from the repository layer.
/// </summary>
public sealed record LoginHistoryRecord
{
    public int Id { get; init; }
    public int UserId { get; init; }
    public DateTime LoginAt { get; init; }
    public DateTime? LogoutAt { get; init; }
    public string? IpAddress { get; init; }
    public bool IsSuccessful { get; init; }
    public string? FailureReason { get; init; }
    public double? SessionDurationMinutes { get; init; }
}
