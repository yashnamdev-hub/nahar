using Elasticsearch.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nest;
using Serilog;

namespace MC.DMS.Infrastructure.Search;

/// <summary>
/// Extension methods for registering ElasticSearch services and configuring the NEST client.
/// Configures ICU analyzer for Gurmukhi/Punjabi text support.
/// </summary>
public static class ElasticSearchConfiguration
{
    /// <summary>
    /// Registers the NEST ElasticClient and ElasticSearchService into the DI container.
    /// Reads configuration from "ElasticSearch:Url" and "ElasticSearch:IndexName".
    /// </summary>
    public static IServiceCollection AddElasticSearch(this IServiceCollection services, IConfiguration configuration)
    {
        var url = configuration["ElasticSearch:Url"] ?? "http://localhost:9200";
        var indexName = configuration["ElasticSearch:IndexName"] ?? "mc_dms_documents";

        var settings = new ConnectionSettings(new Uri(url))
            .DefaultIndex(indexName)
            .DefaultMappingFor<DocumentSearchModel>(m => m
                .IndexName(indexName)
                .IdProperty(d => d.Id))
            .EnableApiVersioningHeader()
            .ThrowExceptions(false)
            .RequestTimeout(TimeSpan.FromSeconds(30))
            .MaxRetryTimeout(TimeSpan.FromSeconds(60))
            .MaximumRetries(3);

        var client = new ElasticClient(settings);
        services.AddSingleton<IElasticClient>(client);

        return services;
    }

    /// <summary>
    /// Ensures the ElasticSearch index exists with proper mappings and ICU analyzer settings.
    /// Call this during application startup.
    /// </summary>
    public static async Task EnsureIndexCreatedAsync(IElasticClient client, IConfiguration configuration, ILogger logger)
    {
        var indexName = configuration["ElasticSearch:IndexName"] ?? "mc_dms_documents";

        try
        {
            var existsResponse = await client.Indices.ExistsAsync(indexName);
            if (existsResponse.Exists)
            {
                logger.Information("ElasticSearch index '{IndexName}' already exists", indexName);
                return;
            }

            var createResponse = await client.Indices.CreateAsync(indexName, c => c
                .Settings(s => s
                    .NumberOfShards(2)
                    .NumberOfReplicas(1)
                    .Analysis(a => a
                        .Analyzers(an => an
                            .Icu("icu_analyzer", icu => icu)
                            .Custom("bilingual_analyzer", ca => ca
                                .Tokenizer("icu_tokenizer")
                                .Filters("icu_folding", "lowercase")
                            )
                        )
                        .Tokenizers(t => t
                            .Icu("icu_tokenizer", it => it)
                        )
                        .TokenFilters(tf => tf
                            .IcuFolding("icu_folding", icf => icf)
                        )
                    )
                )
                .Map<DocumentSearchModel>(m => m
                    .AutoMap()
                    .Properties(p => p
                        .Text(t => t
                            .Name(n => n.Title)
                            .Analyzer("standard")
                            .Fields(f => f
                                .Text(tt => tt.Name("bilingual").Analyzer("bilingual_analyzer"))
                            )
                        )
                        .Text(t => t
                            .Name(n => n.TitlePa)
                            .Analyzer("icu_analyzer")
                        )
                        .Text(t => t
                            .Name(n => n.ExtractedText)
                            .Analyzer("standard")
                            .Fields(f => f
                                .Text(tt => tt.Name("bilingual").Analyzer("bilingual_analyzer"))
                            )
                        )
                        .Keyword(k => k.Name(n => n.Id))
                        .Keyword(k => k.Name(n => n.Category))
                        .Keyword(k => k.Name(n => n.CategoryId))
                        .Keyword(k => k.Name(n => n.Status))
                        .Keyword(k => k.Name(n => n.FileExtension))
                        .Keyword(k => k.Name(n => n.DepartmentId))
                        .Keyword(k => k.Name(n => n.ZoneId))
                        .Keyword(k => k.Name(n => n.WardId))
                        .Keyword(k => k.Name(n => n.Tags))
                        .Keyword(k => k.Name(n => n.UploadedBy))
                        .Keyword(k => k.Name(n => n.MimeType))
                        .Number(n => n.Name(d => d.FileSizeBytes).Type(NumberType.Long))
                        .Date(d => d.Name(n => n.CreatedAt).Format("strict_date_optional_time||epoch_millis"))
                        .Date(d => d.Name(n => n.UpdatedAt).Format("strict_date_optional_time||epoch_millis"))
                    )
                )
            );

            if (createResponse.IsValid)
            {
                logger.Information("Created ElasticSearch index '{IndexName}' with ICU analyzer for Gurmukhi support", indexName);
            }
            else
            {
                logger.Warning(
                    "Failed to create ElasticSearch index '{IndexName}': {Error}. Search will fallback to SQL Server.",
                    indexName, createResponse.OriginalException?.Message ?? createResponse.ServerError?.Error?.Reason);
            }
        }
        catch (Exception ex)
        {
            logger.Warning(ex,
                "ElasticSearch is unavailable during startup. Search will fallback to SQL Server LIKE search.");
        }
    }
}
