using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Append-only repository for document audit trail records.
/// </summary>
public sealed class DocumentAuditRepository : IDocumentAuditRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public DocumentAuditRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<long> InsertAsync(
        int documentId,
        string? documentNumber,
        int? userId,
        string? userName,
        string? userRole,
        string? zoneName,
        string? departmentName,
        string actionType,
        string actionDescription,
        string? oldValues,
        string? newValues,
        string ipAddress,
        string? userAgent,
        string? locationOrBranch = null,
        string accessChannel = "WebPortal",
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[Adt].[sp_DocumentAuditTrail_Insert]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@iDocumentId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@sDocumentNumber", SqlDbType.NVarChar, 100) { Value = (object?)documentNumber ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = (object?)userId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sUserName", SqlDbType.NVarChar, 150) { Value = (object?)userName ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sUserRole", SqlDbType.NVarChar, 50) { Value = (object?)userRole ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sZoneName", SqlDbType.NVarChar, 50) { Value = (object?)zoneName ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sDepartmentName", SqlDbType.NVarChar, 100) { Value = (object?)departmentName ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sActionType", SqlDbType.NVarChar, 50) { Value = actionType });
        cmd.Parameters.Add(new SqlParameter("@sActionDescription", SqlDbType.NVarChar, 500) { Value = actionDescription });
        cmd.Parameters.Add(new SqlParameter("@jsOldValues", SqlDbType.NVarChar, -1) { Value = (object?)oldValues ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@jsNewValues", SqlDbType.NVarChar, -1) { Value = (object?)newValues ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sIpAddress", SqlDbType.NVarChar, 50) { Value = ipAddress });
        cmd.Parameters.Add(new SqlParameter("@sUserAgent", SqlDbType.NVarChar, 500) { Value = (object?)userAgent ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sLocationOrBranch", SqlDbType.NVarChar, 100) { Value = (object?)locationOrBranch ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sAccessChannel", SqlDbType.NVarChar, 50) { Value = accessChannel });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(result)!;
    }

    public async Task<PagedResult<DocumentAuditRecord>> GetByDocumentAsync(
        int documentId,
        PaginationParams pagination,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[Adt].[sp_DocumentAuditTrail_GetByDocument]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@iDocumentId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@page", SqlDbType.Int) { Value = pagination.Page });
        cmd.Parameters.Add(new SqlParameter("@pageSize", SqlDbType.Int) { Value = pagination.PageSize });

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        long totalCount = 0;
        if (await reader.ReadAsync(ct))
        {
            totalCount = reader.GetInt32(0);
        }

        var items = new List<DocumentAuditRecord>();
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                items.Add(MapRecord(reader));
            }
        }

        return new PagedResult<DocumentAuditRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<PagedResult<DocumentAuditRecord>> GetPagedAsync(
        DateTime? fromDate,
        DateTime? toDate,
        int? userId,
        string? actionType,
        string? zoneName,
        string? departmentName,
        string? searchTerm,
        PaginationParams pagination,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[Adt].[sp_DocumentAuditTrail_GetPaged]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@fromDate", SqlDbType.DateTime2) { Value = (object?)fromDate ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@toDate", SqlDbType.DateTime2) { Value = (object?)toDate ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = (object?)userId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sActionType", SqlDbType.NVarChar, 50) { Value = (object?)actionType ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sZoneName", SqlDbType.NVarChar, 50) { Value = (object?)zoneName ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sDepartmentName", SqlDbType.NVarChar, 100) { Value = (object?)departmentName ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sSearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)searchTerm ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@page", SqlDbType.Int) { Value = pagination.Page });
        cmd.Parameters.Add(new SqlParameter("@pageSize", SqlDbType.Int) { Value = pagination.PageSize });

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        long totalCount = 0;
        if (await reader.ReadAsync(ct))
        {
            totalCount = reader.GetInt32(0);
        }

        var items = new List<DocumentAuditRecord>();
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                items.Add(MapRecord(reader));
            }
        }

        return new PagedResult<DocumentAuditRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    private static DocumentAuditRecord MapRecord(DbDataReader reader)
    {
        return new DocumentAuditRecord
        {
            AuditTrailId = reader.GetInt64(reader.GetOrdinal("iAuditTrailId")),
            DocumentId = reader.GetInt32(reader.GetOrdinal("iDocumentId")),
            DocumentNumber = reader.IsDBNull(reader.GetOrdinal("sDocumentNumber")) ? null : reader.GetString(reader.GetOrdinal("sDocumentNumber")),
            UserId = reader.IsDBNull(reader.GetOrdinal("iUserId")) ? null : reader.GetInt32(reader.GetOrdinal("iUserId")),
            UserName = reader.IsDBNull(reader.GetOrdinal("sUserName")) ? null : reader.GetString(reader.GetOrdinal("sUserName")),
            UserRole = reader.IsDBNull(reader.GetOrdinal("sUserRole")) ? null : reader.GetString(reader.GetOrdinal("sUserRole")),
            ZoneName = reader.IsDBNull(reader.GetOrdinal("sZoneName")) ? null : reader.GetString(reader.GetOrdinal("sZoneName")),
            DepartmentName = reader.IsDBNull(reader.GetOrdinal("sDepartmentName")) ? null : reader.GetString(reader.GetOrdinal("sDepartmentName")),
            ActionType = reader.GetString(reader.GetOrdinal("sActionType")),
            ActionDescription = reader.GetString(reader.GetOrdinal("sActionDescription")),
            OldValues = reader.IsDBNull(reader.GetOrdinal("jsOldValues")) ? null : reader.GetString(reader.GetOrdinal("jsOldValues")),
            NewValues = reader.IsDBNull(reader.GetOrdinal("jsNewValues")) ? null : reader.GetString(reader.GetOrdinal("jsNewValues")),
            IpAddress = reader.GetString(reader.GetOrdinal("sIpAddress")),
            UserAgent = reader.IsDBNull(reader.GetOrdinal("sUserAgent")) ? null : reader.GetString(reader.GetOrdinal("sUserAgent")),
            LocationOrBranch = reader.IsDBNull(reader.GetOrdinal("sLocationOrBranch")) ? null : reader.GetString(reader.GetOrdinal("sLocationOrBranch")),
            AccessChannel = reader.GetString(reader.GetOrdinal("sAccessChannel")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtCreatedAt"))
        };
    }
}
