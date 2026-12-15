using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// Repository for category CRUD operations using stored procedures.
/// Requirements: 8.1, 8.3, 8.4
/// </summary>
public sealed class CategoryRepository : ICategoryRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public CategoryRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// Retrieves a category by its unique identifier.
    /// </summary>
    public async Task<CategoryRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_category_get_by_id", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return MapCategoryRecord(reader);
        }

        return null;
    }

    /// <summary>
    /// Retrieves all active categories.
    /// </summary>
    public async Task<IReadOnlyList<CategoryRecord>> GetAllActiveAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[master].[SP_Form_Data]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@sMode", SqlDbType.VarChar, 50) { Value = "Category" });

        var results = new List<CategoryRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            int catId;
            string catName;
            if (reader.FieldCount >= 3 && reader.GetName(0).Equals("iDepartmentId", StringComparison.OrdinalIgnoreCase))
            {
                catId = reader.GetInt32(1);
                catName = reader.GetString(2);
            }
            else if (reader.FieldCount >= 3 && reader.GetFieldType(0) == typeof(int) && reader.GetFieldType(1) == typeof(int))
            {
                catId = reader.GetInt32(1);
                catName = reader.GetString(2);
            }
            else
            {
                catId = reader.GetInt32(0);
                catName = reader.GetString(1);
            }

            results.Add(new CategoryRecord
            {
                Id = catId,
                Name = catName,
                Description = null,
                NamePa = null,
                ColorCode = "#94a3b8",
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }

        return results;
    }

    /// <summary>
    /// Retrieves a paged list of categories.
    /// </summary>
    public async Task<PagedResult<CategoryRecord>> GetPagedAsync(PaginationParams pagination, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Get total count
        await using var countCmd = new SqlCommand("sp_category_count", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return new PagedResult<CategoryRecord>(Array.Empty<CategoryRecord>(), 0, pagination.Page, pagination.PageSize);
        }

        // Get page
        await using var cmd = new SqlCommand("sp_category_get_paged", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@pageSize", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<CategoryRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(MapCategoryRecord(reader));
        }

        return new PagedResult<CategoryRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    /// <summary>
    /// Retrieves categories with the count of associated documents.
    /// </summary>
    public async Task<IReadOnlyList<CategoryWithCountRecord>> GetAllWithDocumentCountAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_category_get_all_with_document_count", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        var results = new List<CategoryWithCountRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var descOrdinal = reader.GetOrdinal("tdescription");
            var namePaOrdinal = reader.GetOrdinal("scategory_name_pa");
            results.Add(new CategoryWithCountRecord
            {
                Id = reader.GetInt32(reader.GetOrdinal("uid")),
                Name = reader.GetString(reader.GetOrdinal("scategory_name")),
                NamePa = reader.IsDBNull(namePaOrdinal) ? null : reader.GetString(namePaOrdinal),
                Description = reader.IsDBNull(descOrdinal) ? null : reader.GetString(descOrdinal),
                ColorCode = reader.GetString(reader.GetOrdinal("scolor_code")),
                IsActive = reader.GetBoolean(reader.GetOrdinal("bis_active")),
                DocumentCount = reader.GetInt32(reader.GetOrdinal("document_count")),
                CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
                UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
            });
        }

        return results;
    }

    /// <summary>
    /// Creates a new category and returns the generated ID.
    /// </summary>
    public async Task<int> CreateAsync(string name, string? namePa, string? description, string colorCode, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_category_insert", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = name });
        cmd.Parameters.Add(new SqlParameter("@namePa", SqlDbType.NVarChar, 200) { Value = (object?)namePa ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@description", SqlDbType.NVarChar, -1) { Value = (object?)description ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@colorCode", SqlDbType.NVarChar, 10) { Value = colorCode });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    /// <summary>
    /// Updates an existing category.
    /// </summary>
    public async Task<bool> UpdateAsync(int id, string name, string? namePa, string? description, string colorCode, bool isActive, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_category_update", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 200) { Value = name });
        cmd.Parameters.Add(new SqlParameter("@namePa", SqlDbType.NVarChar, 200) { Value = (object?)namePa ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@description", SqlDbType.NVarChar, -1) { Value = (object?)description ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@colorCode", SqlDbType.NVarChar, 10) { Value = colorCode });
        cmd.Parameters.Add(new SqlParameter("@isActive", SqlDbType.Bit) { Value = isActive });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    /// <summary>
    /// Soft-deletes a category by setting bis_active to 0.
    /// </summary>
    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_category_deactivate", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    private static CategoryRecord MapCategoryRecord(DbDataReader reader)
    {
        var descOrdinal = reader.GetOrdinal("tdescription");
        var namePaOrdinal = reader.GetOrdinal("scategory_name_pa");

        return new CategoryRecord
        {
            Id = reader.GetInt32(reader.GetOrdinal("uid")),
            Name = reader.GetString(reader.GetOrdinal("scategory_name")),
            NamePa = reader.IsDBNull(namePaOrdinal) ? null : reader.GetString(namePaOrdinal),
            Description = reader.IsDBNull(descOrdinal) ? null : reader.GetString(descOrdinal),
            ColorCode = reader.GetString(reader.GetOrdinal("scolor_code")),
            IsActive = reader.GetBoolean(reader.GetOrdinal("bis_active")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at")),
            UpdatedAt = reader.GetDateTime(reader.GetOrdinal("dtupdated_at"))
        };
    }
}
