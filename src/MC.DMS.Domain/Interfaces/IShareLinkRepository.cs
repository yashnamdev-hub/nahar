using MC.DMS.Domain.Entities;

namespace MC.DMS.Domain.Interfaces;

/// <summary>
/// Repository contract for share link persistence operations.
/// </summary>
public interface IShareLinkRepository
{
    Task<int> CreateAsync(ShareLink shareLink, CancellationToken ct = default);
    Task<ShareLink?> GetByTokenAsync(string accessToken, CancellationToken ct = default);
    Task<bool> DeactivateAsync(int shareLinkId, CancellationToken ct = default);
    Task<bool> IncrementViewsAsync(int shareLinkId, CancellationToken ct = default);
}
