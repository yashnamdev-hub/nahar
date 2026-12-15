using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for notification log records using stored procedures.
/// </summary>
public sealed class NotificationLogRepository : INotificationLogRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public NotificationLogRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<int> InsertAsync(
        int userId,
        string channel,
        string templateName,
        string messageContent,
        string deliveryStatus,
        string? externalMessageId,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[Adt].[sp_NotificationLog]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "insert" });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = userId });
        cmd.Parameters.Add(new SqlParameter("@sChannel", SqlDbType.NVarChar, 50) { Value = channel });
        cmd.Parameters.Add(new SqlParameter("@sTemplateName", SqlDbType.NVarChar, 200) { Value = templateName });
        cmd.Parameters.Add(new SqlParameter("@sMessageContent", SqlDbType.NVarChar, -1) { Value = messageContent });
        cmd.Parameters.Add(new SqlParameter("@sDeliveryStatus", SqlDbType.NVarChar, 50) { Value = deliveryStatus });
        cmd.Parameters.Add(new SqlParameter("@sExternalMessageId", SqlDbType.NVarChar, 200) { Value = (object?)externalMessageId ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<bool> UpdateDeliveryStatusAsync(int id, string deliveryStatus, DateTime? deliveredAt, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[Adt].[sp_NotificationLog]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "updateStatus" });
        cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@sDeliveryStatus", SqlDbType.NVarChar, 50) { Value = deliveryStatus });
        cmd.Parameters.Add(new SqlParameter("@dtDeliveredAt", SqlDbType.DateTime2) { Value = (object?)deliveredAt ?? DBNull.Value });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> IncrementRetryCountAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[Adt].[sp_NotificationLog]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "incrementRetry" });
        cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = id });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<PagedResult<NotificationLogRecord>> GetByUserAsync(int userId, PaginationParams pagination, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        await using var countCmd = new SqlCommand("[Adt].[sp_NotificationLog]", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "countByUser" });
        countCmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = userId });
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<NotificationLogRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        await using var cmd = new SqlCommand("[Adt].[sp_NotificationLog]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 50) { Value = "getPagedByUser" });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = userId });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<NotificationLogRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var idOrdinal = GetColumnOrdinal(reader, "iNotificationLogId", "uid", "Id");
            var userOrdinal = GetColumnOrdinal(reader, "iUserId", "uuser_id", "UserId");
            var channelOrdinal = GetColumnOrdinal(reader, "sChannel", "schannel", "Channel");
            var tplOrdinal = GetColumnOrdinal(reader, "sTemplateName", "stemplate_name", "TemplateName");
            var msgOrdinal = GetColumnOrdinal(reader, "sMessageContent", "tmessage_content", "MessageContent");
            var statusOrdinal = GetColumnOrdinal(reader, "sDeliveryStatus", "sdelivery_status", "DeliveryStatus");
            var retryOrdinal = GetColumnOrdinal(reader, "iRetryCount", "iretry_count", "RetryCount");
            var extOrdinal = GetColumnOrdinal(reader, "sExternalMessageId", "sexternal_message_id", "ExternalMessageId");
            var createdOrdinal = GetColumnOrdinal(reader, "dtCreatedAt", "dtcreated_at", "CreatedAt");
            var delOrdinal = GetColumnOrdinal(reader, "dtDeliveredAt", "dtdelivered_at", "DeliveredAt");

            items.Add(new NotificationLogRecord
            {
                Id = idOrdinal.HasValue ? reader.GetInt32(idOrdinal.Value) : 0,
                UserId = userOrdinal.HasValue ? reader.GetInt32(userOrdinal.Value) : userId,
                Channel = channelOrdinal.HasValue && !reader.IsDBNull(channelOrdinal.Value) ? reader.GetString(channelOrdinal.Value) : string.Empty,
                TemplateName = tplOrdinal.HasValue && !reader.IsDBNull(tplOrdinal.Value) ? reader.GetString(tplOrdinal.Value) : string.Empty,
                MessageContent = msgOrdinal.HasValue && !reader.IsDBNull(msgOrdinal.Value) ? reader.GetString(msgOrdinal.Value) : string.Empty,
                DeliveryStatus = statusOrdinal.HasValue && !reader.IsDBNull(statusOrdinal.Value) ? reader.GetString(statusOrdinal.Value) : string.Empty,
                RetryCount = retryOrdinal.HasValue && !reader.IsDBNull(retryOrdinal.Value) ? reader.GetInt32(retryOrdinal.Value) : 0,
                ExternalMessageId = extOrdinal.HasValue && !reader.IsDBNull(extOrdinal.Value) ? reader.GetString(extOrdinal.Value) : null,
                CreatedAt = createdOrdinal.HasValue && !reader.IsDBNull(createdOrdinal.Value) ? reader.GetDateTime(createdOrdinal.Value) : DateTime.UtcNow,
                DeliveredAt = delOrdinal.HasValue && !reader.IsDBNull(delOrdinal.Value) ? reader.GetDateTime(delOrdinal.Value) : null
            });
        }

        return new PagedResult<NotificationLogRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    private static int? GetColumnOrdinal(DbDataReader reader, params string[] columnNames)
    {
        for (int i = 0; i < reader.FieldCount; i++)
        {
            var fieldName = reader.GetName(i);
            foreach (var col in columnNames)
            {
                if (string.Equals(fieldName, col, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }
        return null;
    }
}
