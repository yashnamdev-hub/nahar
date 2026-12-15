using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for deed_records CRUD operations using stored procedures.
/// Requirements: 9.1, 9.2, 9.5
/// </summary>
public sealed class DeedRepository : IDeedRecordRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public DeedRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<DeedRecordEntry?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_deed_get_by_id", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapDeedRecordEntry(reader);
        }

        return null;
    }

    public async Task<DeedRecordEntry?> GetByDeedNumberAsync(string deedNumber, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_deed_get_by_number", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@deedNumber", SqlDbType.NVarChar, 100) { Value = deedNumber });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapDeedRecordEntry(reader);
        }

        return null;
    }

    public async Task<PagedResult<DeedRecordEntry>> GetPagedAsync(PaginationParams pagination, int? zoneId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Count
        await using var countCmd = new SqlCommand("sp_deed_count_all_paged", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<DeedRecordEntry>.Empty(pagination.Page, pagination.PageSize);
        }

        // Data
        await using var cmd = new SqlCommand("sp_deed_get_all_paged", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<DeedRecordEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(MapDeedRecordEntry(reader));
        }

        return new PagedResult<DeedRecordEntry>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<PagedResult<DeedRecordEntry>> SearchAsync(string searchText, PaginationParams pagination, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Count
        await using var countCmd = new SqlCommand("sp_deed_count_paged", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        countCmd.Parameters.Add(new SqlParameter("@searchText", SqlDbType.NVarChar, 200) { Value = searchText });
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<DeedRecordEntry>.Empty(pagination.Page, pagination.PageSize);
        }

        // Data
        await using var cmd = new SqlCommand("sp_deed_get_paged", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@searchText", SqlDbType.NVarChar, 200) { Value = searchText });
        cmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<DeedRecordEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(MapDeedRecordEntry(reader));
        }

        return new PagedResult<DeedRecordEntry>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<int> CreateAsync(CreateDeedParams deed, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_deed_insert", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@deedNumber", SqlDbType.NVarChar, 100) { Value = deed.DeedNumber });
        cmd.Parameters.Add(new SqlParameter("@grantorName", SqlDbType.NVarChar, 300) { Value = deed.GrantorName });
        cmd.Parameters.Add(new SqlParameter("@granteeName", SqlDbType.NVarChar, 300) { Value = deed.GranteeName });
        cmd.Parameters.Add(new SqlParameter("@recordedDate", SqlDbType.DateTime2) { Value = deed.RecordedDate.ToDateTime(TimeOnly.MinValue) });
        cmd.Parameters.Add(new SqlParameter("@bookNumber", SqlDbType.NVarChar, 50) { Value = (object?)deed.BookNumber ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@pageNumber", SqlDbType.NVarChar, 50) { Value = (object?)deed.PageNumber ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@propertyDescription", SqlDbType.NVarChar, -1) { Value = (object?)deed.PropertyDescription ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)deed.ZoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@wardId", SqlDbType.Int) { Value = (object?)deed.WardId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@createdBy", SqlDbType.Int) { Value = deed.CreatedBy });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<bool> UpdateAsync(int id, UpdateDeedParams deed, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_deed_update", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@deedNumber", SqlDbType.NVarChar, 100) { Value = deed.DeedNumber });
        cmd.Parameters.Add(new SqlParameter("@grantorName", SqlDbType.NVarChar, 300) { Value = deed.GrantorName });
        cmd.Parameters.Add(new SqlParameter("@granteeName", SqlDbType.NVarChar, 300) { Value = deed.GranteeName });
        cmd.Parameters.Add(new SqlParameter("@recordedDate", SqlDbType.DateTime2) { Value = deed.RecordedDate.ToDateTime(TimeOnly.MinValue) });
        cmd.Parameters.Add(new SqlParameter("@bookNumber", SqlDbType.NVarChar, 50) { Value = (object?)deed.BookNumber ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@pageNumber", SqlDbType.NVarChar, 50) { Value = (object?)deed.PageNumber ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@propertyDescription", SqlDbType.NVarChar, -1) { Value = (object?)deed.PropertyDescription ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)deed.ZoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@wardId", SqlDbType.Int) { Value = (object?)deed.WardId ?? DBNull.Value });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_deed_delete", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> AttachDocumentAsync(int deedId, int documentId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_deed_document_attach", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@deedId", SqlDbType.Int) { Value = deedId });
        cmd.Parameters.Add(new SqlParameter("@documentId", SqlDbType.Int) { Value = documentId });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> DetachDocumentAsync(int deedId, int documentId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_deed_document_detach", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@deedId", SqlDbType.Int) { Value = deedId });
        cmd.Parameters.Add(new SqlParameter("@documentId", SqlDbType.Int) { Value = documentId });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<IReadOnlyList<int>> GetAttachedDocumentIdsAsync(int deedId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_deed_document_get_attached", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@deedId", SqlDbType.Int) { Value = deedId });

        var ids = new List<int>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            ids.Add(reader.GetInt32(0));
        }

        return ids;
    }

    private static DeedRecordEntry MapDeedRecordEntry(DbDataReader reader)
    {
        var bookOrdinal = reader.GetOrdinal("sbook_number");
        var pageOrdinal = reader.GetOrdinal("spage_number");
        var descOrdinal = reader.GetOrdinal("tproperty_description");
        var zoneOrdinal = reader.GetOrdinal("uzone_id");
        var wardOrdinal = reader.GetOrdinal("uward_id");

        return new DeedRecordEntry
        {
            Id = reader.GetInt32(reader.GetOrdinal("uid")),
            DeedNumber = reader.GetString(reader.GetOrdinal("sdeed_number")),
            GrantorName = reader.GetString(reader.GetOrdinal("sgrantor_name")),
            GranteeName = reader.GetString(reader.GetOrdinal("sgrantee_name")),
            RecordedDate = reader.GetDateTime(reader.GetOrdinal("dtrecorded_date")),
            BookNumber = reader.IsDBNull(bookOrdinal) ? null : reader.GetString(bookOrdinal),
            PageNumber = reader.IsDBNull(pageOrdinal) ? null : reader.GetString(pageOrdinal),
            PropertyDescription = reader.IsDBNull(descOrdinal) ? null : reader.GetString(descOrdinal),
            ZoneId = reader.IsDBNull(zoneOrdinal) ? null : reader.GetInt32(zoneOrdinal),
            WardId = reader.IsDBNull(wardOrdinal) ? null : reader.GetInt32(wardOrdinal),
            CreatedBy = reader.GetInt32(reader.GetOrdinal("ucreated_by")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
        };
    }
}
