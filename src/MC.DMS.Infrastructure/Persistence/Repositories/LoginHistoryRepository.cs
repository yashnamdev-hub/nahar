using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for login history records using stored procedures.
/// Requirements: 22.1
/// </summary>
public sealed class LoginHistoryRepository : ILoginHistoryRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public LoginHistoryRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// Inserts a new login history record using the stored procedure.
    /// </summary>
    public async Task<int> InsertAsync(
        int userId,
        string? ipAddress,
        bool isSuccessful,
        string? failureReason,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_loginhistory_insert", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = userId });
        cmd.Parameters.Add(new SqlParameter("@ipAddress", SqlDbType.NVarChar, 50) { Value = (object?)ipAddress ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@isSuccessful", SqlDbType.Bit) { Value = isSuccessful });
        cmd.Parameters.Add(new SqlParameter("@failureReason", SqlDbType.NVarChar, 500) { Value = (object?)failureReason ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        var insertedId = Convert.ToInt32(result)!;

        if (isSuccessful)
        {
            try
            {
                await using var updateCmd = new SqlCommand(
                    "UPDATE [master].[User] SET [dtLastLogin] = SYSDATETIMEOFFSET() WHERE [iUserId] = @userId",
                    (SqlConnection)connection);
                updateCmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = userId });
                await updateCmd.ExecuteNonQueryAsync(ct);
            }
            catch
            {
                // Non-fatal: do not block login if user table update fails
            }
        }

        return insertedId;
    }

    /// <summary>
    /// Records a logout event by updating the session duration and logout timestamp.
    /// </summary>
    public async Task<bool> RecordLogoutAsync(int loginHistoryId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_loginhistory_record_logout", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = loginHistoryId });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    /// <summary>
    /// Retrieves login history for a specific user with optional date filtering.
    /// </summary>
    public async Task<PagedResult<LoginHistoryRecord>> GetByUserAsync(
        int userId,
        PaginationParams pagination,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Get total count
        await using var countCmd = new SqlCommand("sp_loginhistory_count_by_user", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = userId });
        countCmd.Parameters.Add(new SqlParameter("@fromDate", SqlDbType.DateTime2) { Value = (object?)fromDate ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@toDate", SqlDbType.DateTime2) { Value = (object?)toDate ?? DBNull.Value });
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return new PagedResult<LoginHistoryRecord>(Array.Empty<LoginHistoryRecord>(), 0, pagination.Page, pagination.PageSize);
        }

        // Get page
        await using var cmd = new SqlCommand("sp_loginhistory_get_by_user", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = userId });
        cmd.Parameters.Add(new SqlParameter("@fromDate", SqlDbType.DateTime2) { Value = (object?)fromDate ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@toDate", SqlDbType.DateTime2) { Value = (object?)toDate ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<LoginHistoryRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(MapLoginHistoryRecord(reader));
        }

        return new PagedResult<LoginHistoryRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    private static LoginHistoryRecord MapLoginHistoryRecord(DbDataReader reader)
    {
        var logoutOrdinal = reader.GetOrdinal("dtlogout_at");
        var ipOrdinal = reader.GetOrdinal("sip_address");
        var failureOrdinal = reader.GetOrdinal("sfailure_reason");
        var durationOrdinal = reader.GetOrdinal("isession_duration_minutes");

        return new LoginHistoryRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("uid")),
            UserId = reader.GetInt32(reader.GetOrdinal("uuser_id")),
            LoginAt = reader.GetDateTime(reader.GetOrdinal("dtlogin_at")),
            LogoutAt = reader.IsDBNull(logoutOrdinal) ? null : reader.GetDateTime(logoutOrdinal),
            IpAddress = reader.IsDBNull(ipOrdinal) ? null : reader.GetString(ipOrdinal),
            IsSuccessful = reader.GetBoolean(reader.GetOrdinal("bis_successful")),
            FailureReason = reader.IsDBNull(failureOrdinal) ? null : reader.GetString(failureOrdinal),
            SessionDurationMinutes = reader.IsDBNull(durationOrdinal) ? null : reader.GetInt32(durationOrdinal)
        };
    }
}
