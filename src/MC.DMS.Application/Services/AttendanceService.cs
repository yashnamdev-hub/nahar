using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements attendance tracking operations.
/// </summary>
public sealed class AttendanceService : IAttendanceService
{
    private readonly ILoginHistoryRepository _loginHistoryRepository;
    private readonly IUserRepository _userRepository;

    public AttendanceService(
        ILoginHistoryRepository loginHistoryRepository,
        IUserRepository userRepository)
    {
        _loginHistoryRepository = loginHistoryRepository;
        _userRepository = userRepository;
    }

    public async Task<Result<PagedResult<AttendanceRecord>>> GetAttendanceAsync(
        PaginationParams pagination, DateTime? date, int callerId, int? callerZoneId, int? callerDepartmentId, CancellationToken ct = default)
    {
        // Determine date scope (default to today)
        var targetDate = date?.Date ?? DateTime.UtcNow.Date;
        var startOfDay = targetDate;
        var endOfDay = targetDate.AddDays(1);

        // Get users scoped by zone/department
        var users = await _userRepository.GetAllForReportAsync(
            callerZoneId,
            callerDepartmentId,
            ct);

        var records = new List<AttendanceRecord>();

        foreach (var user in users)
        {
            // Get login history for the target date
            var loginHistory = await _loginHistoryRepository.GetByUserAsync(
                user.Id,
                new PaginationParams(1, 100),
                startOfDay,
                endOfDay,
                ct);

            var successfulLogins = loginHistory.Items
                .Where(l => l.IsSuccessful)
                .OrderBy(l => l.LoginAt)
                .ToList();

            var isLoggedIn = successfulLogins.Count > 0;
            var firstLogin = successfulLogins.FirstOrDefault();
            var lastLogin = successfulLogins.LastOrDefault();

            records.Add(new AttendanceRecord
            {
                UserId = user.Id,
                FullName = user.FullName,
                DepartmentName = user.DepartmentName,
                ZoneName = user.ZoneName,
                IsLoggedInToday = isLoggedIn,
                LoginTime = firstLogin?.LoginAt,
                LastActiveTime = lastLogin?.LogoutAt ?? lastLogin?.LoginAt,
                IpAddress = firstLogin?.IpAddress
            });
        }

        // Apply pagination
        var totalCount = records.Count;
        var pagedRecords = records
            .Skip(pagination.Offset)
            .Take(pagination.PageSize)
            .ToList()
            .AsReadOnly();

        var result = new PagedResult<AttendanceRecord>(
            pagedRecords,
            totalCount,
            pagination.Page,
            pagination.PageSize);

        return Result<PagedResult<AttendanceRecord>>.Success(result);
    }

    public async Task<Result<PresentTodayResult>> GetPresentTodayAsync(
        int callerId, int? callerZoneId, int? callerDepartmentId, CancellationToken ct = default)
    {
        var today = DateTime.UtcNow.Date;
        var endOfDay = today.AddDays(1);

        // Get users scoped by zone/department
        var users = await _userRepository.GetAllForReportAsync(
            callerZoneId,
            callerDepartmentId,
            ct);

        var presentCount = 0;

        foreach (var user in users)
        {
            var loginHistory = await _loginHistoryRepository.GetByUserAsync(
                user.Id,
                new PaginationParams(1, 1),
                today,
                endOfDay,
                ct);

            // Count if user has at least one successful login today
            if (loginHistory.Items.Any(l => l.IsSuccessful))
            {
                presentCount++;
            }
        }

        return Result<PresentTodayResult>.Success(
            new PresentTodayResult(presentCount, today));
    }
}
