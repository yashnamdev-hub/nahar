using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Append-only repository for audit log records using stored procedures.
/// Requirements: 16.5, 22.1
/// </summary>
public sealed class AuditLogRepository : IAuditLogRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public AuditLogRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<int> InsertAsync(
        int? userId,
        string action,
        string entityType,
        int? entityId,
        string details,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[Adt].[sp_AuditLogInsert]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.NVarChar, 50) { Value = action });
        cmd.Parameters.Add(new SqlParameter("@sEntityType", SqlDbType.NVarChar, 50) { Value = entityType });
        cmd.Parameters.Add(new SqlParameter("@iEntityId", SqlDbType.Int) { Value = (object?)entityId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@jsDetails", SqlDbType.NVarChar, -1) { Value = details });
        cmd.Parameters.Add(new SqlParameter("@sIpAddress", SqlDbType.NVarChar, 45) { Value = (object?)ipAddress ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sUserAgent", SqlDbType.NVarChar, 500) { Value = (object?)userAgent ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = (object?)userId ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<PagedResult<AuditLogRecord>> GetPagedByUserAsync(int userId, PaginationParams pagination, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Get total count
        await using var countCmd = new SqlCommand("sp_auditlog_count_by_user", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = userId });
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<AuditLogRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        // Get page
        await using var cmd = new SqlCommand("sp_auditlog_get_paged_by_user", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@userId", SqlDbType.Int) { Value = userId });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<AuditLogRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(MapAuditLogRecord(reader));
        }

        return new PagedResult<AuditLogRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<PagedResult<AuditLogRecord>> GetPagedByEntityAsync(string entityType, int entityId, PaginationParams pagination, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Get total count
        await using var countCmd = new SqlCommand("sp_auditlog_count_by_entity", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@entityType", SqlDbType.NVarChar, 100) { Value = entityType });
        countCmd.Parameters.Add(new SqlParameter("@entityId", SqlDbType.Int) { Value = entityId });
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<AuditLogRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        // Get page
        await using var cmd = new SqlCommand("sp_auditlog_get_paged_by_entity", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@entityType", SqlDbType.NVarChar, 100) { Value = entityType });
        cmd.Parameters.Add(new SqlParameter("@entityId", SqlDbType.Int) { Value = entityId });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<AuditLogRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(MapAuditLogRecord(reader));
        }

        return new PagedResult<AuditLogRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<IReadOnlyDictionary<int, int>> GetCategoryViewCountsAsync(
        DateTime fromDate,
        DateTime toDate,
        int? zoneId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_auditlog_get_category_view_counts", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@fromDate", SqlDbType.DateTime2) { Value = fromDate });
        cmd.Parameters.Add(new SqlParameter("@toDate", SqlDbType.DateTime2) { Value = toDate });
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });

        var results = new Dictionary<int, int>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var categoryId = reader.GetInt32(0);
            var count = reader.GetInt32(1);
            results[categoryId] = count;
        }

        return results;
    }

    public async Task<IReadOnlyList<DepartmentReportRecord>> GetDepartmentReportAsync(
        DateTime fromDate,
        DateTime toDate,
        int? zoneId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_auditlog_get_department_report", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@fromDate", SqlDbType.DateTime2) { Value = fromDate });
        cmd.Parameters.Add(new SqlParameter("@toDate", SqlDbType.DateTime2) { Value = toDate });
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });

        var results = new List<DepartmentReportRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var zoneNameOrdinal = reader.GetOrdinal("zone_name");
            results.Add(new DepartmentReportRecord
            {
                DepartmentId = reader.GetInt32(reader.GetOrdinal("department_id")),
                DepartmentName = reader.GetString(reader.GetOrdinal("department_name")),
                ZoneName = reader.IsDBNull(zoneNameOrdinal) ? null : reader.GetString(zoneNameOrdinal),
                DocumentsUploaded = reader.GetInt32(reader.GetOrdinal("documents_uploaded")),
                DocumentsScanned = reader.GetInt32(reader.GetOrdinal("documents_scanned")),
                DocumentsIndexed = reader.GetInt32(reader.GetOrdinal("documents_indexed")),
                TotalStorageBytes = reader.GetInt64(reader.GetOrdinal("total_storage_bytes"))
            });
        }

        return results;
    }

    private static AuditLogRecord MapAuditLogRecord(DbDataReader reader)
    {
        var userIdOrdinal = reader.GetOrdinal("uuser_id");
        var entityIdOrdinal = reader.GetOrdinal("uentity_id");
        var ipOrdinal = reader.GetOrdinal("sip_address");
        var uaOrdinal = reader.GetOrdinal("suser_agent");

        return new AuditLogRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("uid")),
            UserId = reader.IsDBNull(userIdOrdinal) ? null : reader.GetInt32(userIdOrdinal),
            Action = reader.GetString(reader.GetOrdinal("saction")),
            EntityType = reader.GetString(reader.GetOrdinal("sentity_type")),
            EntityId = reader.IsDBNull(entityIdOrdinal) ? null : reader.GetInt32(entityIdOrdinal),
            Details = reader.GetString(reader.GetOrdinal("jsdetails")),
            IpAddress = reader.IsDBNull(ipOrdinal) ? null : reader.GetString(ipOrdinal),
            UserAgent = reader.IsDBNull(uaOrdinal) ? null : reader.GetString(uaOrdinal),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at"))
        };
    }
}
