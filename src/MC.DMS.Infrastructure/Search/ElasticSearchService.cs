using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Nest;
using Serilog;

namespace MC.DMS.Infrastructure.Search;

/// <summary>
/// Full-text search service backed by ElasticSearch with ICU analyzer for Gurmukhi/Punjabi.
/// Falls back to SQL Server LIKE-based search when ElasticSearch is unavailable.
/// </summary>
public sealed class ElasticSearchService : ISearchService
{
    private readonly IElasticClient _elasticClient;
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly string _indexName;
    private readonly Serilog.ILogger _logger;

    public ElasticSearchService(
        IElasticClient elasticClient,
        IDbConnectionFactory connectionFactory,
        IConfiguration configuration,
        Serilog.ILogger logger)
    {
        _elasticClient = elasticClient;
        _connectionFactory = connectionFactory;
        _indexName = configuration["ElasticSearch:IndexName"] ?? "mc_dms_documents";
        _logger = logger.ForContext<ElasticSearchService>();
    }

    /// <inheritdoc />
    public async Task IndexDocumentAsync(SearchDocument document, CancellationToken ct = default)
    {
        var model = MapToSearchModel(document);

        try
        {
            var response = await _elasticClient.IndexAsync(model, idx => idx
                .Index(_indexName)
                .Id(model.Id)
                .Refresh(Elasticsearch.Net.Refresh.WaitFor), ct);

            if (!response.IsValid)
            {
                _logger.Warning(
                    "Failed to index document {DocumentId} in ElasticSearch: {Error}",
                    document.Id, response.OriginalException?.Message ?? response.ServerError?.Error?.Reason);
            }
            else
            {
                _logger.Information("Indexed document {DocumentId} in ElasticSearch", document.Id);
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "ElasticSearch indexing failed for document {DocumentId}. Document will be searchable via SQL Server fallback.", document.Id);
        }
    }

    /// <inheritdoc />
    public async Task RemoveDocumentAsync(int documentId, CancellationToken ct = default)
    {
        try
        {
            var response = await _elasticClient.DeleteAsync<DocumentSearchModel>(
                documentId,
                d => d.Index(_indexName),
                ct);

            if (!response.IsValid && response.Result != Result.NotFound)
            {
                _logger.Warning(
                    "Failed to remove document {DocumentId} from ElasticSearch index: {Error}",
                    documentId, response.OriginalException?.Message ?? response.ServerError?.Error?.Reason);
            }
            else
            {
                _logger.Information("Removed document {DocumentId} from ElasticSearch index", documentId);
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to remove document {DocumentId} from ElasticSearch index", documentId);
        }
    }

    /// <inheritdoc />
    public async Task<PagedResult<SearchHit>> SearchAsync(SearchQuery query, PaginationParams pagination, CancellationToken ct = default)
    {
        try
        {
            return await SearchElasticAsync(query, pagination, ct);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "ElasticSearch unavailable, falling back to SQL Server LIKE search");
            return await SearchSqlFallbackAsync(query, pagination, ct);
        }
    }

    private async Task<PagedResult<SearchHit>> SearchElasticAsync(SearchQuery query, PaginationParams pagination, CancellationToken ct)
    {
        var response = await _elasticClient.SearchAsync<DocumentSearchModel>(s => s
            .Index(_indexName)
            .From(pagination.Offset)
            .Size(pagination.PageSize)
            .Query(q => BuildElasticQuery(q, query))
            .Highlight(h => h
                .Fields(
                    f => f.Field(d => d.Title).PreTags("<em>").PostTags("</em>"),
                    f => f.Field(d => d.TitlePa).PreTags("<em>").PostTags("</em>"),
                    f => f.Field(d => d.ExtractedText)
                        .PreTags("<em>").PostTags("</em>")
                        .FragmentSize(200)
                        .NumberOfFragments(1)
                )
            )
            .Sort(ss => BuildSort(ss, query))
            .TrackTotalHits(true), ct);

        if (!response.IsValid)
        {
            throw new InvalidOperationException(
                $"ElasticSearch query failed: {response.OriginalException?.Message ?? response.ServerError?.Error?.Reason}");
        }

        var hits = response.Hits.Select(hit =>
        {
            var highlight = hit.Highlight?.Values.SelectMany(v => v).FirstOrDefault();
            return new SearchHit
            {
                DocumentId = hit.Source.Id,
                Title = hit.Source.Title,
                Filename = hit.Source.Filename,
                Category = hit.Source.Category,
                Status = hit.Source.Status,
                FileType = hit.Source.FileExtension,
                FileSizeBytes = hit.Source.FileSizeBytes,
                CreatedAt = hit.Source.CreatedAt,
                Tags = hit.Source.Tags?.ToList() ?? new List<string>(),
                Highlight = highlight,
                Score = hit.Score ?? 0
            };
        }).ToList();

        var totalCount = response.Total;

        return new PagedResult<SearchHit>(hits, totalCount, pagination.Page, pagination.PageSize);
    }

    private QueryContainer BuildElasticQuery(QueryContainerDescriptor<DocumentSearchModel> q, SearchQuery query)
    {
        var must = new List<Func<QueryContainerDescriptor<DocumentSearchModel>, QueryContainer>>();
        var filter = new List<Func<QueryContainerDescriptor<DocumentSearchModel>, QueryContainer>>();

        // Full-text query across title, title_pa, filename, and extracted text
        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            must.Add(m => m.MultiMatch(mm => mm
                .Fields(f => f
                    .Field(d => d.Title, boost: 3)
                    .Field(d => d.TitlePa, boost: 3)
                    .Field(d => d.Filename, boost: 2)
                    .Field(d => d.ExtractedText)
                    .Field(d => d.Tags, boost: 2)
                )
                .Query(query.Text)
                .Type(TextQueryType.BestFields)
                .Fuzziness(Fuzziness.Auto)
            ));
        }

        // Category filter
        if (query.CategoryId.HasValue)
        {
            filter.Add(f => f.Term(t => t
                .Field(d => d.CategoryId)
                .Value(query.CategoryId.Value)));
        }

        // Status filter
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            filter.Add(f => f.Term(t => t
                .Field(d => d.Status)
                .Value(query.Status)));
        }

        // File type filter
        if (!string.IsNullOrWhiteSpace(query.FileType))
        {
            filter.Add(f => f.Term(t => t
                .Field(d => d.FileExtension)
                .Value(query.FileType)));
        }

        // Zone filter
        if (query.ZoneId.HasValue)
        {
            filter.Add(f => f.Term(t => t
                .Field(d => d.ZoneId)
                .Value(query.ZoneId.Value)));
        }

        // Department filter
        if (query.DepartmentId.HasValue)
        {
            filter.Add(f => f.Term(t => t
                .Field(d => d.DepartmentId)
                .Value(query.DepartmentId.Value)));
        }

        // Date range filter
        if (query.FromDate.HasValue || query.ToDate.HasValue)
        {
            filter.Add(f => f.DateRange(dr =>
            {
                dr = dr.Field(d => d.CreatedAt);
                if (query.FromDate.HasValue)
                    dr = dr.GreaterThanOrEquals(query.FromDate.Value);
                if (query.ToDate.HasValue)
                    dr = dr.LessThanOrEquals(query.ToDate.Value);
                return dr;
            }));
        }

        return q.Bool(b =>
        {
            if (must.Count > 0)
                b = b.Must(must.ToArray());
            if (filter.Count > 0)
                b = b.Filter(filter.ToArray());
            // If no must clauses, match all
            if (must.Count == 0)
                b = b.Must(m => m.MatchAll());
            return b;
        });
    }

    private static IPromise<IList<ISort>> BuildSort(SortDescriptor<DocumentSearchModel> ss, SearchQuery query)
    {
        return query.SortBy?.ToLowerInvariant() switch
        {
            "date" => ss.Descending(d => d.CreatedAt),
            "title" => ss.Ascending(d => d.Title.Suffix("keyword")),
            _ => ss.Descending(SortSpecialField.Score).Descending(d => d.CreatedAt) // "relevance" default
        };
    }

    /// <summary>
    /// SQL Server LIKE-based fallback search when ElasticSearch is unavailable.
    /// </summary>
    private async Task<PagedResult<SearchHit>> SearchSqlFallbackAsync(
        SearchQuery query, PaginationParams pagination, CancellationToken ct)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        var conditions = new List<string> { "(d.bIsDeleted = 0 OR d.bIsDeleted = 0)" };
        var parameters = new List<SqlParameter>();
        var paramIndex = 0;

        // LIKE-based text search
        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            conditions.Add($"(d.sDocTitle LIKE @p{paramIndex} OR d.sFileName LIKE @p{paramIndex} OR d.sExtractedText LIKE @p{paramIndex} OR d.stitle LIKE @p{paramIndex} OR d.sfile_name LIKE @p{paramIndex} OR d.textracted_text LIKE @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.NVarChar, 500) { Value = $"%{query.Text}%" });
            paramIndex++;
        }

        // Category filter
        if (query.CategoryId.HasValue)
        {
            conditions.Add($"(d.iCategoryId = @p{paramIndex} OR d.ucategory_id = @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.Int) { Value = query.CategoryId.Value });
            paramIndex++;
        }

        // Status filter
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            conditions.Add($"(d.sStatus = @p{paramIndex} OR d.iStatusId = @p{paramIndex} OR d.sstatus = @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.NVarChar, 50) { Value = query.Status });
            paramIndex++;
        }

        // File type filter
        if (!string.IsNullOrWhiteSpace(query.FileType))
        {
            conditions.Add($"(d.sFileExtension = @p{paramIndex} OR d.sfile_extension = @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.NVarChar, 20) { Value = query.FileType });
            paramIndex++;
        }

        // Zone filter
        if (query.ZoneId.HasValue)
        {
            conditions.Add($"(d.iZoneId = @p{paramIndex} OR d.uzone_id = @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.Int) { Value = query.ZoneId.Value });
            paramIndex++;
        }

        // Department filter
        if (query.DepartmentId.HasValue)
        {
            conditions.Add($"(d.iDepartmentId = @p{paramIndex} OR d.udepartment_id = @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.Int) { Value = query.DepartmentId.Value });
            paramIndex++;
        }

        // Date range
        if (query.FromDate.HasValue)
        {
            conditions.Add($"(d.dtCreatedDate >= @p{paramIndex} OR d.dtcreated_at >= @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.DateTime2) { Value = query.FromDate.Value });
            paramIndex++;
        }

        if (query.ToDate.HasValue)
        {
            conditions.Add($"(d.dtCreatedDate <= @p{paramIndex} OR d.dtcreated_at <= @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.DateTime2) { Value = query.ToDate.Value });
            paramIndex++;
        }

        var whereClause = string.Join(" AND ", conditions);

        // Count query
        var countSql = $"SELECT COUNT(*) FROM [dms].[Documents] d WHERE {whereClause}";
        await using var countCmd = new SqlCommand(countSql, (SqlConnection)connection);
        countCmd.Parameters.AddRange(parameters.ToArray());
        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));

        if (totalCount == 0)
        {
            return PagedResult<SearchHit>.Empty(pagination.Page, pagination.PageSize);
        }

        // Data query
        var dataSql = $@"
            SELECT COALESCE(d.iDocId, d.uid) AS id, 
                   COALESCE(d.sDocTitle, d.stitle) AS title, 
                   COALESCE(d.sFileName, d.sfile_name) AS file_name, 
                   CASE WHEN COALESCE(d.sExtractedText, d.textracted_text) IS NOT NULL 
                        THEN LEFT(COALESCE(d.sExtractedText, d.textracted_text), 200) 
                        ELSE NULL END AS highlight,
                   COALESCE(c.sCategoryName, c.scategory_name, c.sname) AS category_name,
                   COALESCE(d.sStatus, d.sstatus) AS status,
                   COALESCE(d.sFileExtension, d.sfile_extension) AS file_extension,
                   COALESCE(d.dFileSize, d.lfile_size_bytes) AS file_size_bytes,
                   COALESCE(d.dtCreatedDate, d.dtcreated_at) AS created_at
            FROM [dms].[Documents] d
            LEFT JOIN [dms].[Categories] c ON d.iCategoryId = c.iCategoryId OR d.ucategory_id = c.uid
            WHERE {whereClause}
            ORDER BY COALESCE(d.dtCreatedDate, d.dtcreated_at) DESC
            OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY";

        await using var dataCmd = new SqlCommand(dataSql, (SqlConnection)connection);
        // Re-add parameters
        foreach (var p in parameters)
        {
            dataCmd.Parameters.Add(new SqlParameter(p.ParameterName, p.SqlDbType) { Value = p.Value });
        }
        dataCmd.Parameters.Add(new SqlParameter("@pageSize", SqlDbType.Int) { Value = pagination.PageSize });
        dataCmd.Parameters.Add(new SqlParameter("@offset", SqlDbType.Int) { Value = pagination.Offset });

        var hits = new List<SearchHit>();
        await using var reader = await dataCmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            hits.Add(new SearchHit
            {
                DocumentId = Convert.ToInt32(reader.GetValue(0)),
                Title = reader.GetString(1),
                Filename = reader.GetString(2),
                Highlight = reader.IsDBNull(3) ? null : reader.GetString(3),
                Score = 0,
                Category = reader.IsDBNull(4) ? null : reader.GetString(4),
                Status = reader.IsDBNull(5) ? null : reader.GetString(5),
                FileType = reader.IsDBNull(6) ? null : reader.GetString(6),
                FileSizeBytes = reader.IsDBNull(7) ? 0 : Convert.ToInt64(reader.GetValue(7)),
                CreatedAt = reader.IsDBNull(8) ? DateTime.MinValue : reader.GetDateTime(8)
            });
        }

        return new PagedResult<SearchHit>(hits, totalCount, pagination.Page, pagination.PageSize);
    }

    private static DocumentSearchModel MapToSearchModel(SearchDocument document)
    {
        return new DocumentSearchModel
        {
            Id = document.Id,
            Title = document.Title,
            TitlePa = document.TitlePa,
            Filename = document.Filename,
            ExtractedText = document.ExtractedText,
            Category = document.Category,
            DepartmentId = document.DepartmentId,
            ZoneId = document.ZoneId,
            Tags = document.Tags?.ToList() ?? new List<string>(),
            CreatedAt = document.CreatedAt
        };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetSuggestionsAsync(SearchSuggestionsQuery query, CancellationToken ct = default)
    {
        try
        {
            return await GetSuggestionsElasticAsync(query, ct);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "ElasticSearch unavailable for suggestions, falling back to SQL Server");
            return await GetSuggestionsSqlFallbackAsync(query, ct);
        }
    }

    private async Task<IReadOnlyList<string>> GetSuggestionsElasticAsync(SearchSuggestionsQuery query, CancellationToken ct)
    {
        var response = await _elasticClient.SearchAsync<DocumentSearchModel>(s => s
            .Index(_indexName)
            .Size(query.MaxSuggestions)
            .Source(src => src.Includes(i => i.Field(d => d.Title)))
            .Query(q =>
            {
                var must = new List<Func<QueryContainerDescriptor<DocumentSearchModel>, QueryContainer>>();
                var filter = new List<Func<QueryContainerDescriptor<DocumentSearchModel>, QueryContainer>>();

                must.Add(m => m.MultiMatch(mm => mm
                    .Fields(f => f
                        .Field(d => d.Title, boost: 3)
                        .Field(d => d.TitlePa, boost: 3)
                        .Field(d => d.Filename, boost: 2)
                    )
                    .Query(query.PartialText)
                    .Type(TextQueryType.PhrasePrefix)
                ));

                if (query.ZoneId.HasValue)
                {
                    filter.Add(f => f.Term(t => t.Field(d => d.ZoneId).Value(query.ZoneId.Value)));
                }

                if (query.DepartmentId.HasValue)
                {
                    filter.Add(f => f.Term(t => t.Field(d => d.DepartmentId).Value(query.DepartmentId.Value)));
                }

                return q.Bool(b =>
                {
                    b = b.Must(must.ToArray());
                    if (filter.Count > 0)
                        b = b.Filter(filter.ToArray());
                    return b;
                });
            }), ct);

        if (!response.IsValid)
        {
            throw new InvalidOperationException(
                $"ElasticSearch suggestion query failed: {response.OriginalException?.Message ?? response.ServerError?.Error?.Reason}");
        }

        return response.Documents
            .Select(d => d.Title)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct()
            .ToList();
    }

    private async Task<IReadOnlyList<string>> GetSuggestionsSqlFallbackAsync(SearchSuggestionsQuery query, CancellationToken ct)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        var conditions = new List<string> { "(d.bIsDeleted = 0 OR d.bIsDeleted = 0)" };
        var parameters = new List<SqlParameter>();
        var paramIndex = 0;

        conditions.Add($"(d.sDocTitle LIKE @p{paramIndex} OR d.stitle LIKE @p{paramIndex})");
        parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.NVarChar, 500) { Value = $"%{query.PartialText}%" });
        paramIndex++;

        if (query.ZoneId.HasValue)
        {
            conditions.Add($"(d.iZoneId = @p{paramIndex} OR d.uzone_id = @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.Int) { Value = query.ZoneId.Value });
            paramIndex++;
        }

        if (query.DepartmentId.HasValue)
        {
            conditions.Add($"(d.iDepartmentId = @p{paramIndex} OR d.udepartment_id = @p{paramIndex})");
            parameters.Add(new SqlParameter($"@p{paramIndex}", SqlDbType.Int) { Value = query.DepartmentId.Value });
            paramIndex++;
        }

        var whereClause = string.Join(" AND ", conditions);

        var sql = $@"
            SELECT DISTINCT TOP (@limit) COALESCE(d.sDocTitle, d.stitle) AS title
            FROM [dms].[Documents] d
            WHERE {whereClause}
            ORDER BY title";

        await using var cmd = new SqlCommand(sql, (SqlConnection)connection);
        cmd.Parameters.AddRange(parameters.ToArray());
        cmd.Parameters.Add(new SqlParameter("@limit", SqlDbType.Int) { Value = query.MaxSuggestions });

        var suggestions = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            suggestions.Add(reader.GetString(0));
        }

        return suggestions;
    }
}
