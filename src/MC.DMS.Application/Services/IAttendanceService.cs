using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Application service for attendance tracking derived from login_history.
/// </summary>
public interface IAttendanceService
{
    Task<Result<PagedResult<AttendanceRecord>>> GetAttendanceAsync(
        PaginationParams pagination, DateTime? date, int callerId, int? callerZoneId, int? callerDepartmentId, CancellationToken ct = default);

    Task<Result<PresentTodayResult>> GetPresentTodayAsync(
        int callerId, int? callerZoneId, int? callerDepartmentId, CancellationToken ct = default);
}
