using System.Data;
using System.Data.Common;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Pagination;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// ADO.NET repository for document CRUD operations using stored procedures.
/// </summary>
public sealed class DocumentRepository : IDocumentRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public DocumentRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<DocumentRecord?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_document_get_by_id]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });

        await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
        if (await reader.ReadAsync(ct))
        {
            return MapDocumentRecord(reader);
        }

        return null;
    }

    public async Task<DocumentRecord?> GetByIndexIdAsync(int docIndexId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_Document_GetByIndexId]", (SqlConnection)connection);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = docIndexId });

            await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
            if (await reader.ReadAsync(ct))
            {
                return MapDocumentRecord(reader);
            }
            return null;
        }
        catch (SqlException ex) when (ex.Number == 2812) // SP not deployed yet, use direct query fallback
        {
            await using var queryCmd = new SqlCommand(@"
                SELECT TOP (1) d.*
                FROM [dms].[Documents] d
                WHERE (
                        (d.[iDocIndexId] IS NOT NULL AND d.[iDocIndexId] = @docIndexId)
                        OR d.[sFileNumber] = (SELECT [sFileNumber] FROM [dms].[DocumentIndex] WHERE [iDocIndexId] = @docIndexId)
                      )
                  AND d.[bIsDeleted] = 0
                  AND d.[dFileSize] > 0
                ORDER BY d.[iVersion] DESC, d.[iDocId] DESC", (SqlConnection)connection);
            queryCmd.Parameters.Add(new SqlParameter("@docIndexId", SqlDbType.Int) { Value = docIndexId });

            await using var reader = await queryCmd.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
            if (await reader.ReadAsync(ct))
            {
                return MapDocumentRecord(reader);
            }
            return null;
        }
    }

    public async Task<int> ReplaceDocumentAsync(int documentId, DocumentRecord newVersion, string? changeNotes, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var transaction = ((SqlConnection)connection).BeginTransaction();

        try
        {
            // 1. Fetch current active document details
            await using var getCmd = new SqlCommand(
                "SELECT * FROM [dms].[Documents] WHERE [iDocId] = @id AND [bIsDeleted] = 0",
                (SqlConnection)connection, transaction);
            getCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = documentId });

            DocumentRecord? currentDoc = null;
            await using (var reader = await getCmd.ExecuteReaderAsync(CommandBehavior.SingleRow, ct))
            {
                if (await reader.ReadAsync(ct))
                {
                    currentDoc = MapDocumentRecord(reader);
                }
            }

            if (currentDoc is null)
            {
                throw new InvalidOperationException($"Document with ID {documentId} not found or is deleted.");
            }

            // 2. Archive current version to [dms].[DocumentVersions] if table exists
            try
            {
                await using var archiveCmd = new SqlCommand(@"
                    IF OBJECT_ID(N'[dms].[DocumentVersions]', N'U') IS NOT NULL
                    BEGIN
                        INSERT INTO [dms].[DocumentVersions]
                        (
                            [iDocId], [iVersionNumber], [sFileName], [sOriginalFileName], [sFileExtension],
                            [lFileSizeBytes], [sMimeType], [sStorageKey], [sEncryptionKeyId], [sFileHash],
                            [iTotalPages], [sChangeNotes], [iUploadedBy], [dtCreatedAt]
                        )
                        VALUES
                        (
                            @docId, @versionNum, @fileName, @origFileName, @fileExt,
                            @fileSize, @mimeType, @storageKey, @encKeyId, @fileHash,
                            @totalPages, @notes, @uploadedBy, SYSDATETIMEOFFSET()
                        )
                    END", (SqlConnection)connection, transaction);

                archiveCmd.Parameters.Add(new SqlParameter("@docId", SqlDbType.Int) { Value = documentId });
                archiveCmd.Parameters.Add(new SqlParameter("@versionNum", SqlDbType.Int) { Value = currentDoc.Version });
                archiveCmd.Parameters.Add(new SqlParameter("@fileName", SqlDbType.NVarChar, 500) { Value = currentDoc.Filename });
                archiveCmd.Parameters.Add(new SqlParameter("@origFileName", SqlDbType.NVarChar, 500) { Value = (object?)currentDoc.Filename ?? DBNull.Value });
                archiveCmd.Parameters.Add(new SqlParameter("@fileExt", SqlDbType.NVarChar, 20) { Value = currentDoc.FileExtension });
                archiveCmd.Parameters.Add(new SqlParameter("@fileSize", SqlDbType.BigInt) { Value = currentDoc.FileSizeBytes });
                archiveCmd.Parameters.Add(new SqlParameter("@mimeType", SqlDbType.NVarChar, 100) { Value = currentDoc.MimeType });
                archiveCmd.Parameters.Add(new SqlParameter("@storageKey", SqlDbType.NVarChar, 1000) { Value = currentDoc.StorageKey });
                archiveCmd.Parameters.Add(new SqlParameter("@encKeyId", SqlDbType.NVarChar, 100) { Value = (object?)currentDoc.EncryptionKeyId ?? DBNull.Value });
                archiveCmd.Parameters.Add(new SqlParameter("@fileHash", SqlDbType.NVarChar, 64) { Value = (object?)currentDoc.FileHash ?? DBNull.Value });
                archiveCmd.Parameters.Add(new SqlParameter("@totalPages", SqlDbType.Int) { Value = (object?)currentDoc.TotalPages ?? DBNull.Value });
                archiveCmd.Parameters.Add(new SqlParameter("@notes", SqlDbType.NVarChar, 1000) { Value = (object?)changeNotes ?? "Document replacement uploaded by Maker" });
                archiveCmd.Parameters.Add(new SqlParameter("@uploadedBy", SqlDbType.Int) { Value = currentDoc.UploadedBy });

                await archiveCmd.ExecuteNonQueryAsync(ct);
            }
            catch
            {
                // Non-fatal if table not initialized yet
            }

            // 3. Update active document to Version N+1 with new file details, retaining existing metadata
            int nextVersion = currentDoc.Version + 1;
            await using var updateCmd = new SqlCommand(@"
                UPDATE [dms].[Documents]
                SET
                    [sFileName] = @fileName,
                    [sOriginalFileName] = @origFileName,
                    [sFileExtension] = @fileExt,
                    [dFileSize] = @fileSize,
                    [sMimeType] = @mimeType,
                    [sStorageKey] = @storageKey,
                    [sFilePath] = @storageKey,
                    [sEncryptionKeyId] = @encKeyId,
                    [sFileHash] = @fileHash,
                    [iTotalPages] = @totalPages,
                    [iProcessedPages] = @processedPages,
                    [iVersion] = @version,
                    [dtUpdatedAt] = SYSDATETIMEOFFSET(),
                    [iDocIndexId] = COALESCE(@docIndexId, [iDocIndexId])
                WHERE [iDocId] = @docId", (SqlConnection)connection, transaction);

            updateCmd.Parameters.Add(new SqlParameter("@docId", SqlDbType.Int) { Value = documentId });
            updateCmd.Parameters.Add(new SqlParameter("@fileName", SqlDbType.NVarChar, 500) { Value = newVersion.Filename });
            updateCmd.Parameters.Add(new SqlParameter("@origFileName", SqlDbType.NVarChar, 500) { Value = (object?)newVersion.Filename ?? DBNull.Value });
            updateCmd.Parameters.Add(new SqlParameter("@fileExt", SqlDbType.NVarChar, 20) { Value = newVersion.FileExtension });
            updateCmd.Parameters.Add(new SqlParameter("@fileSize", SqlDbType.BigInt) { Value = newVersion.FileSizeBytes });
            updateCmd.Parameters.Add(new SqlParameter("@mimeType", SqlDbType.NVarChar, 100) { Value = newVersion.MimeType });
            updateCmd.Parameters.Add(new SqlParameter("@storageKey", SqlDbType.NVarChar, 1000) { Value = newVersion.StorageKey });
            updateCmd.Parameters.Add(new SqlParameter("@encKeyId", SqlDbType.NVarChar, 100) { Value = (object?)newVersion.EncryptionKeyId ?? DBNull.Value });
            updateCmd.Parameters.Add(new SqlParameter("@fileHash", SqlDbType.NVarChar, 64) { Value = (object?)newVersion.FileHash ?? DBNull.Value });
            updateCmd.Parameters.Add(new SqlParameter("@totalPages", SqlDbType.Int) { Value = (object?)newVersion.TotalPages ?? DBNull.Value });
            updateCmd.Parameters.Add(new SqlParameter("@processedPages", SqlDbType.Int) { Value = (object?)newVersion.ProcessedPages ?? DBNull.Value });
            updateCmd.Parameters.Add(new SqlParameter("@version", SqlDbType.Int) { Value = nextVersion });
            updateCmd.Parameters.Add(new SqlParameter("@docIndexId", SqlDbType.Int) { Value = (object?)newVersion.DocIndexId ?? DBNull.Value });

            await updateCmd.ExecuteNonQueryAsync(ct);

            await transaction.CommitAsync(ct);
            return nextVersion;
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<PagedResult<DocumentSummaryRecord>> GetPagedAsync(
        DocumentFilterParams filter,
        PaginationParams pagination,
        int? scopedZoneId = null,
        int? scopedDepartmentId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        int? statusId = null;
        string? digitizationStatus = null;
        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            var raw = filter.Status.Trim();
            if (int.TryParse(raw, out var sid))
            {
                statusId = sid;
            }
            else if (raw.Equals("Pending Metadata", StringComparison.OrdinalIgnoreCase) ||
                     raw.Equals("Pending Agency Check", StringComparison.OrdinalIgnoreCase) ||
                     raw.Equals("Under Agency Review", StringComparison.OrdinalIgnoreCase) ||
                     raw.Equals("Agency Approved", StringComparison.OrdinalIgnoreCase) ||
                     raw.Equals("Agency Rejected", StringComparison.OrdinalIgnoreCase))
            {
                digitizationStatus = raw;
            }
            else
            {
                statusId = raw.ToLowerInvariant() switch
                {
                    "pending" => 16,
                    "active" => 17,
                    "archived" => 18,
                    "trashed" => 19,
                    _ => null
                };
                if (!statusId.HasValue)
                {
                    digitizationStatus = raw;
                }
            }
        }

        await using var dataCmd = new SqlCommand("dms.sp_GetDocumentRegister", (SqlConnection)connection);
        dataCmd.CommandType = CommandType.StoredProcedure;
        
        dataCmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = (object?)filter.UploadedBy ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@sSearch", SqlDbType.NVarChar, 200) { Value = !string.IsNullOrWhiteSpace(filter.SearchText) ? filter.SearchText : DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)filter.CategoryId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@iStatusId", SqlDbType.Int) { Value = (object?)statusId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@sDigitizationStatus", SqlDbType.NVarChar, 100) { Value = (object?)digitizationStatus ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@ZoneId", SqlDbType.Int) { Value = (object?)filter.ZoneId ?? (object?)scopedZoneId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@DepartmentId", SqlDbType.Int) { Value = (object?)filter.DepartmentId ?? (object?)scopedDepartmentId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@WardId", SqlDbType.Int) { Value = DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pagination.Page });
        dataCmd.Parameters.Add(new SqlParameter("@PageSize", SqlDbType.Int) { Value = pagination.PageSize });
        dataCmd.Parameters.Add(new SqlParameter("@FromDate", SqlDbType.Date) { Value = (object?)filter.FromDate?.Date ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@ToDate", SqlDbType.Date) { Value = (object?)filter.ToDate?.Date ?? DBNull.Value });

        var items = new List<DocumentSummaryRecord>();
        long totalCount = 0;
        try
        {
            await using var reader = await dataCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                if (totalCount == 0)
                {
                    totalCount = reader.GetInt32(reader.GetOrdinal("TotalCount"));
                }

                var catOrdinal = reader.GetOrdinal("sCategoryName");
                var uploaderOrdinal = reader.GetOrdinal("sUploaderName");
                int? uploadedById = null;
                try
                {
                    var uploadedByOrd = reader.GetOrdinal("iUploadedBy");
                    if (!reader.IsDBNull(uploadedByOrd)) uploadedById = reader.GetInt32(uploadedByOrd);
                }
                catch
                {
                    // Field may not exist in legacy schema
                }

                items.Add(new DocumentSummaryRecord
                {
                    Id = reader.GetInt32(reader.GetOrdinal("iDocId")),
                    Title = GetNullableString(reader, "sDocTitle") ?? string.Empty,
                    Filename = GetNullableString(reader, "sFileName") ?? string.Empty,
                    FileNumber = GetNullableString(reader, "sFileNumber"),
                    DigitizationStatus = GetNullableString(reader, "sDigitizationStatus") ?? "Pending Metadata",
                    CategoryName = reader.IsDBNull(catOrdinal) ? null : reader.GetString(catOrdinal),
                    Status = GetNullableString(reader, "sStatus") ?? "Pending",
                    CreatedAt = reader.IsDBNull(reader.GetOrdinal("dtCreatedDate")) ? DateTime.UtcNow : reader.GetDateTime(reader.GetOrdinal("dtCreatedDate")),
                    UploaderName = reader.IsDBNull(uploaderOrdinal) ? null : reader.GetString(uploaderOrdinal),
                    UploadedBy = uploadedById,
                    FileSizeBytes = GetNullableLong(reader, "dFileSize"),
                    FileExtension = GetNullableString(reader, "sFileExtension") ?? string.Empty,
                    TotalPages = GetNullableInt(reader, "iTotalPages") ?? GetNullableInt(reader, "iScannedPageCount") ?? 1,
                    ProcessedPages = GetNullableInt(reader, "iProcessedPages") ?? 1
                });
            }
        }
        catch (SqlException ex) when (ex.Message.Contains("too many arguments", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("parameter", StringComparison.OrdinalIgnoreCase))
        {
            // Inline fallback query when stored procedure is an older version without @FromDate/@ToDate
            const string fallbackSql = @"
                SELECT
                    COUNT(*) OVER() AS TotalCount,
                    d.iDocId,
                    d.sDocTitle,
                    d.sDocTitlePa,
                    d.sFileName,
                    d.sOriginalFileName,
                    d.sFileNumber,
                    d.sFileExtension,
                    d.dFileSize,
                    d.sFilePath,
                    d.dtCreatedDate,
                    ISNULL(d.sDigitizationStatus, ISNULL(s.sStatus, 'Pending Metadata')) AS sDigitizationStatus,
                    ISNULL(s.sStatus, ISNULL(d.sDigitizationStatus, 'Pending')) AS sStatus,
                    c.sCategoryName,
                    u.sFullName AS sUploaderName,
                    d.iUploadedBy,
                    ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1)) AS [iTotalPages],
                    ISNULL(d.[iProcessedPages], ISNULL(d.[iScannedPageCount], 1)) AS [iProcessedPages],
                    ISNULL(d.[iScannedPageCount], ISNULL(d.[iTotalPages], 1)) AS [iScannedPageCount]
                FROM dms.Documents d
                LEFT JOIN master.Status s ON d.iStatusId = s.iStatusId
                LEFT JOIN master.Category c ON d.iCategoryId = c.iCategoryId
                LEFT JOIN master.[User] u ON d.iUploadedBy = u.iUserId
                WHERE
                    d.bIsActive = 1
                    AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                    AND (@iUserId IS NULL OR d.iUploadedBy = @iUserId OR d.iCreatedBy = @iUserId)
                    AND (@FromDate IS NULL OR d.dtCreatedDate >= CAST(@FromDate AS DATETIMEOFFSET))
                    AND (@ToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @ToDate) AS DATETIMEOFFSET))
                    AND (
                        @sSearch IS NULL
                        OR d.sDocTitle LIKE '%' + @sSearch + '%'
                        OR d.sFileName LIKE '%' + @sSearch + '%'
                        OR d.sOriginalFileName LIKE '%' + @sSearch + '%'
                        OR d.sFileNumber LIKE '%' + @sSearch + '%'
                    )
                    AND (@iCategoryId IS NULL OR d.iCategoryId = @iCategoryId)
                    AND (@iStatusId IS NULL OR d.iStatusId = @iStatusId)
                    AND (
                        @sDigitizationStatus IS NULL
                        OR d.sDigitizationStatus = @sDigitizationStatus
                        OR s.sStatus = @sDigitizationStatus
                        OR (@sDigitizationStatus = 'Pending Metadata' AND (d.sDigitizationStatus = 'Pending Metadata' OR d.sDigitizationStatus IS NULL))
                    )
                    AND (@ZoneId IS NULL OR d.iZoneId = @ZoneId)
                    AND (@DepartmentId IS NULL OR d.iDepartmentId = @DepartmentId)
                ORDER BY d.dtCreatedDate DESC
                OFFSET (@PageNumber - 1) * @PageSize ROWS
                FETCH NEXT @PageSize ROWS ONLY;";

            await using var fbCmd = new SqlCommand(fallbackSql, (SqlConnection)connection);
            fbCmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = (object?)filter.UploadedBy ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@sSearch", SqlDbType.NVarChar, 200) { Value = !string.IsNullOrWhiteSpace(filter.SearchText) ? filter.SearchText : DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)filter.CategoryId ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@iStatusId", SqlDbType.Int) { Value = (object?)statusId ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@sDigitizationStatus", SqlDbType.NVarChar, 100) { Value = (object?)digitizationStatus ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@ZoneId", SqlDbType.Int) { Value = (object?)filter.ZoneId ?? (object?)scopedZoneId ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@DepartmentId", SqlDbType.Int) { Value = (object?)filter.DepartmentId ?? (object?)scopedDepartmentId ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pagination.Page });
            fbCmd.Parameters.Add(new SqlParameter("@PageSize", SqlDbType.Int) { Value = pagination.PageSize });
            fbCmd.Parameters.Add(new SqlParameter("@FromDate", SqlDbType.Date) { Value = (object?)filter.FromDate?.Date ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@ToDate", SqlDbType.Date) { Value = (object?)filter.ToDate?.Date ?? DBNull.Value });

            await using var fbReader = await fbCmd.ExecuteReaderAsync(ct);
            while (await fbReader.ReadAsync(ct))
            {
                if (totalCount == 0) totalCount = fbReader.GetInt32(fbReader.GetOrdinal("TotalCount"));
                var catOrdinal = fbReader.GetOrdinal("sCategoryName");
                var uploaderOrdinal = fbReader.GetOrdinal("sUploaderName");
                int? uId = null;
                try
                {
                    var uOrd = fbReader.GetOrdinal("iUploadedBy");
                    if (!fbReader.IsDBNull(uOrd)) uId = fbReader.GetInt32(uOrd);
                }
                catch { }

                items.Add(new DocumentSummaryRecord
                {
                    Id = fbReader.GetInt32(fbReader.GetOrdinal("iDocId")),
                    Title = GetNullableString(fbReader, "sDocTitle") ?? string.Empty,
                    Filename = GetNullableString(fbReader, "sFileName") ?? string.Empty,
                    FileNumber = GetNullableString(fbReader, "sFileNumber"),
                    DigitizationStatus = GetNullableString(fbReader, "sDigitizationStatus") ?? "Pending Metadata",
                    CategoryName = fbReader.IsDBNull(catOrdinal) ? null : fbReader.GetString(catOrdinal),
                    Status = GetNullableString(fbReader, "sStatus") ?? "Pending",
                    CreatedAt = fbReader.IsDBNull(fbReader.GetOrdinal("dtCreatedDate")) ? DateTime.UtcNow : fbReader.GetDateTime(fbReader.GetOrdinal("dtCreatedDate")),
                    UploaderName = fbReader.IsDBNull(uploaderOrdinal) ? null : fbReader.GetString(uploaderOrdinal),
                    UploadedBy = uId,
                    FileSizeBytes = GetNullableLong(fbReader, "dFileSize"),
                    FileExtension = GetNullableString(fbReader, "sFileExtension") ?? string.Empty,
                    TotalPages = GetNullableInt(fbReader, "iTotalPages") ?? GetNullableInt(fbReader, "iScannedPageCount") ?? 1,
                    ProcessedPages = GetNullableInt(fbReader, "iProcessedPages") ?? 1
                });
            }
        }

        // Resilient fallback: If sp_GetDocumentRegister in DB did not project iTotalPages / iProcessedPages,
        // batch-populate the actual page counts from [dms].[Documents]
        if (items.Count > 0)
        {
            var needsPageCountCheck = items.Where(x => x.TotalPages <= 1).Select(x => x.Id).ToList();
            if (needsPageCountCheck.Count > 0)
            {
                try
                {
                    await using var pageCmd = new SqlCommand($@"
                        SELECT [iDocId], [iTotalPages], [iScannedPageCount], [iProcessedPages]
                        FROM [dms].[Documents]
                        WHERE [iDocId] IN ({string.Join(",", needsPageCountCheck)})", (SqlConnection)connection);
                    await using var pageReader = await pageCmd.ExecuteReaderAsync(ct);
                    var pageMap = new Dictionary<int, (int total, int processed)>();
                    while (await pageReader.ReadAsync(ct))
                    {
                        int id = pageReader.GetInt32(0);
                        int total = (!pageReader.IsDBNull(1) ? pageReader.GetInt32(1) : 0);
                        if (total <= 0 && !pageReader.IsDBNull(2)) total = pageReader.GetInt32(2);
                        int processed = (!pageReader.IsDBNull(3) ? pageReader.GetInt32(3) : 0);
                        if (processed <= 0) processed = total;
                        pageMap[id] = (total, processed);
                    }

                    for (int i = 0; i < items.Count; i++)
                    {
                        if (pageMap.TryGetValue(items[i].Id, out var counts) && counts.total > 0)
                        {
                            items[i] = items[i] with
                            {
                                TotalPages = counts.total,
                                ProcessedPages = counts.processed > 0 ? counts.processed : counts.total
                            };
                        }
                    }
                }
                catch
                {
                    // Non-fatal, retain default page counts
                }
            }
        }

        return new PagedResult<DocumentSummaryRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<int> CreateAsync(DocumentRecord document, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        
        int statusId = document.Status.ToLowerInvariant() switch
        {
            "pending_review" or "pending" or "pending metadata" => 16,
            "active" => 17,
            "archived" => 18,
            "trashed" => 19,
            _ => 16
        };

        int fileTypeId = (document.FileExtension ?? string.Empty).ToLowerInvariant().TrimStart('.') switch
        {
            "pdf" => 1,
            "jpg" or "jpeg" => 2,
            "png" => 3,
            "tiff" or "tif" => 4,
            _ => 1
        };

        var fileNumber = !string.IsNullOrWhiteSpace(document.FileNumber) 
            ? document.FileNumber.Trim() 
            : string.Empty;

        await using var cmd = new SqlCommand("[dms].[sp_document_insert]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@sFileNumber", SqlDbType.NVarChar, 500) { Value = fileNumber });
        cmd.Parameters.Add(new SqlParameter("@title", SqlDbType.NVarChar, 500) { Value = document.Title });
        cmd.Parameters.Add(new SqlParameter("@titlePa", SqlDbType.NVarChar, 500) { Value = (object?)document.TitlePa ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@originalFileName", SqlDbType.NVarChar, 500) { Value = (object?)document.Filename ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@fileExtension", SqlDbType.NVarChar, 20) { Value = document.FileExtension });
        cmd.Parameters.Add(new SqlParameter("@fileSizeBytes", SqlDbType.BigInt) { Value = document.FileSizeBytes });
        cmd.Parameters.Add(new SqlParameter("@mimeType", SqlDbType.NVarChar, 100) { Value = document.MimeType });
        cmd.Parameters.Add(new SqlParameter("@storageKey", SqlDbType.NVarChar, 1000) { Value = document.StorageKey });
        cmd.Parameters.Add(new SqlParameter("@encryptionKeyId", SqlDbType.NVarChar, 100) { Value = (object?)document.EncryptionKeyId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = document.ZoneId });
        cmd.Parameters.Add(new SqlParameter("@wardId", SqlDbType.Int) { Value = (object?)document.WardId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@uploadedBy", SqlDbType.Int) { Value = document.UploadedBy });
        cmd.Parameters.Add(new SqlParameter("@description", SqlDbType.NVarChar, -1) { Value = (object?)document.Description ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@extractedText", SqlDbType.NVarChar, -1) { Value = (object?)document.ExtractedText ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ocrLanguage", SqlDbType.NVarChar, 20) { Value = (object?)document.OcrLanguage ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ocrConfidence", SqlDbType.Decimal) { Value = (object?)document.OcrConfidence ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@aiClassification", SqlDbType.NVarChar, 200) { Value = (object?)document.AiClassification ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@aiConfidence", SqlDbType.Decimal) { Value = (object?)document.AiConfidence ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@statusId", SqlDbType.Int) { Value = statusId });
        cmd.Parameters.Add(new SqlParameter("@fileHash", SqlDbType.NVarChar, 64) { Value = (object?)document.FileHash ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@fileTypeId", SqlDbType.Int) { Value = fileTypeId });
        cmd.Parameters.Add(new SqlParameter("@filePath", SqlDbType.NVarChar, 1000) { Value = document.StorageKey });
        cmd.Parameters.Add(new SqlParameter("@totalPages", SqlDbType.Int) { Value = (object?)document.TotalPages ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@processedPages", SqlDbType.Int) { Value = (object?)document.ProcessedPages ?? DBNull.Value });

        int docId = 0;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
            {
                // Check for StatusCode / Message from sp_document_insert
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    if (reader.GetName(i).Equals("StatusCode", StringComparison.OrdinalIgnoreCase))
                    {
                        var statusCode = Convert.ToInt32(reader.GetValue(i));
                        if (statusCode >= 400)
                        {
                            var msg = "File number not found in index or document insertion failed.";
                            try
                            {
                                var msgOrdinal = reader.GetOrdinal("Message");
                                if (!reader.IsDBNull(msgOrdinal)) msg = reader.GetString(msgOrdinal);
                            }
                            catch {}
                            throw new InvalidOperationException(msg);
                        }
                    }
                }

                // Read iDocId
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    if (reader.GetName(i).Equals("iDocId", StringComparison.OrdinalIgnoreCase) && !reader.IsDBNull(i))
                    {
                        docId = Convert.ToInt32(reader.GetValue(i));
                        break;
                    }
                }

                // Fallback: read column 0 as scalar
                if (docId == 0)
                {
                    var firstVal = reader.GetValue(0);
                    if (firstVal != null && firstVal != DBNull.Value)
                    {
                        docId = Convert.ToInt32(firstVal);
                    }
                }
            }
        }

        if (docId <= 0)
        {
            throw new InvalidOperationException("Stored procedure did not return a valid document ID.");
        }

        // Persist page counts directly to dms.Documents (TotalPages, ScannedPageCount, ProcessedPages)
        if (document.TotalPages.HasValue && document.TotalPages.Value > 0)
        {
            try
            {
                await using var updateCmd = new SqlCommand(
                    "UPDATE [dms].[Documents] SET [iTotalPages] = @pages, [iScannedPageCount] = @pages, [iProcessedPages] = @pages WHERE [iDocId] = @docId",
                    (SqlConnection)connection);
                updateCmd.Parameters.Add(new SqlParameter("@pages", SqlDbType.Int) { Value = document.TotalPages.Value });
                updateCmd.Parameters.Add(new SqlParameter("@docId", SqlDbType.Int) { Value = docId });
                await updateCmd.ExecuteNonQueryAsync(ct);
            }
            catch
            {
                // Non-fatal if direct update fails; stored procedure default was already executed
            }
        }

        return docId;
    }

    public async Task<bool> UpdateAsync(DocumentRecord document, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("dms.sp_DocumentUpdate", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = document.Id });
        cmd.Parameters.Add(new SqlParameter("@title", SqlDbType.NVarChar, 500) { Value = document.Title });
        cmd.Parameters.Add(new SqlParameter("@titlePa", SqlDbType.NVarChar, 500) { Value = (object?)document.TitlePa ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@filename", SqlDbType.NVarChar, 500) { Value = document.Filename });
        cmd.Parameters.Add(new SqlParameter("@originalFileName", SqlDbType.NVarChar, 500) { Value = (object?)document.Filename ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@fileExtension", SqlDbType.NVarChar, 20) { Value = document.FileExtension });
        cmd.Parameters.Add(new SqlParameter("@fileSizeBytes", SqlDbType.BigInt) { Value = document.FileSizeBytes });
        cmd.Parameters.Add(new SqlParameter("@fileSize", SqlDbType.BigInt) { Value = document.FileSizeBytes });
        cmd.Parameters.Add(new SqlParameter("@mimeType", SqlDbType.NVarChar, 100) { Value = document.MimeType });
        cmd.Parameters.Add(new SqlParameter("@storageKey", SqlDbType.NVarChar, 500) { Value = document.StorageKey });
        cmd.Parameters.Add(new SqlParameter("@encryptionKeyId", SqlDbType.NVarChar, 100) { Value = document.EncryptionKeyId });
        cmd.Parameters.Add(new SqlParameter("@categoryId", SqlDbType.Int) { Value = (object?)document.CategoryId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int) { Value = document.DepartmentId });
        cmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = document.ZoneId });
        cmd.Parameters.Add(new SqlParameter("@wardId", SqlDbType.Int) { Value = (object?)document.WardId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@description", SqlDbType.NVarChar, -1) { Value = (object?)document.Description ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@extractedText", SqlDbType.NVarChar, -1) { Value = (object?)document.ExtractedText ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ocrLanguage", SqlDbType.NVarChar, 20) { Value = (object?)document.OcrLanguage ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ocrConfidence", SqlDbType.Decimal) { Value = (object?)document.OcrConfidence ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@aiClassification", SqlDbType.NVarChar, 100) { Value = (object?)document.AiClassification ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@aiConfidence", SqlDbType.Decimal) { Value = (object?)document.AiConfidence ?? DBNull.Value });
        int statusId = int.TryParse(document.Status, out var parsedStatusId)
            ? parsedStatusId
            : document.Status.ToLowerInvariant() switch
            {
                "pending_review" => 1,
                "pending" => 1,
                "active" => 2,
                "archived" => 3,
                "trashed" => 4,
                _ => 1
            };
        int fileTypeId = document.FileExtension.TrimStart('.').ToLowerInvariant() switch
        {
            "pdf" => 1,
            "jpg" or "jpeg" => 2,
            "png" => 3,
            "tiff" or "tif" => 4,
            _ => 1
        };

        cmd.Parameters.Add(new SqlParameter("@fileHash", SqlDbType.NVarChar, 128) { Value = (object?)document.FileHash ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@statusId", SqlDbType.Int) { Value = statusId });
        cmd.Parameters.Add(new SqlParameter("@fileTypeId", SqlDbType.Int) { Value = fileTypeId });
        cmd.Parameters.Add(new SqlParameter("@filePath", SqlDbType.NVarChar, 1000) { Value = document.StorageKey });
        cmd.Parameters.Add(new SqlParameter("@updatedBy", SqlDbType.Int) { Value = document.UploadedBy });
        cmd.Parameters.Add(new SqlParameter("@isActive", SqlDbType.Bit) { Value = !document.IsDeleted });
        cmd.Parameters.Add(new SqlParameter("@version", SqlDbType.Int) { Value = document.Version });

        var result = await cmd.ExecuteScalarAsync(ct);
        var rowsAffected = result is not null && result != DBNull.Value ? Convert.ToInt32(result) : 0;
        return rowsAffected > 0;
    }

    public async Task SoftDeleteAsync(int documentId, int deletedByUserId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_document_delete", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@deletedBy", SqlDbType.Int) { Value = deletedByUserId });

        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> RestoreAsync(int documentId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_document_restore", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = documentId });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<bool> PermanentDeleteAsync(int documentId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_document_permanent_delete", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = documentId });

        var rowsAffected = await cmd.ExecuteNonQueryAsync(ct);
        return rowsAffected > 0;
    }

    public async Task<PagedResult<TrashDocumentRecord>> GetTrashAsync(
        PaginationParams pagination,
        int? scopedZoneId = null,
        int? scopedDepartmentId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // Count
        await using var countCmd = new SqlCommand("sp_document_count_trash_paged", (SqlConnection)connection);
        countCmd.CommandType = CommandType.StoredProcedure;
        
        countCmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)scopedZoneId ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int) { Value = (object?)scopedDepartmentId ?? DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@wardId", SqlDbType.Int) { Value = DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@categoryId", SqlDbType.Int) { Value = DBNull.Value });
        countCmd.Parameters.Add(new SqlParameter("@uploadedBy", SqlDbType.Int) { Value = DBNull.Value });

        var totalCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));
        if (totalCount == 0)
        {
            return PagedResult<TrashDocumentRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        // Data
        await using var dataCmd = new SqlCommand("sp_document_get_trash_paged", (SqlConnection)connection);
        dataCmd.CommandType = CommandType.StoredProcedure;
        
        dataCmd.Parameters.Add(new SqlParameter("@zoneId", SqlDbType.Int) { Value = (object?)scopedZoneId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@departmentId", SqlDbType.Int) { Value = (object?)scopedDepartmentId ?? DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@wardId", SqlDbType.Int) { Value = DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@categoryId", SqlDbType.Int) { Value = DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@uploadedBy", SqlDbType.Int) { Value = DBNull.Value });
        dataCmd.Parameters.Add(new SqlParameter("@Limit", SqlDbType.Int) { Value = pagination.PageSize });
        dataCmd.Parameters.Add(new SqlParameter("@Offset", SqlDbType.Int) { Value = pagination.Offset });

        var items = new List<TrashDocumentRecord>();
        await using var reader = await dataCmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var catOrdinal = reader.GetOrdinal("category_name");
            var delAtOrdinal = reader.GetOrdinal("dtdeleted_at");
            var delByOrdinal = reader.GetOrdinal("deleted_by_name");
            var retOrdinal = reader.GetOrdinal("dtretention_expires_at");
            items.Add(new TrashDocumentRecord
            {
                Id = reader.GetInt32(reader.GetOrdinal("uid")),
                Title = reader.GetString(reader.GetOrdinal("stitle")),
                Filename = reader.GetString(reader.GetOrdinal("sfile_name")),
                CategoryName = reader.IsDBNull(catOrdinal) ? null : reader.GetString(catOrdinal),
                DeletedAt = reader.IsDBNull(delAtOrdinal) ? null : reader.GetDateTime(delAtOrdinal),
                DeletedByName = reader.IsDBNull(delByOrdinal) ? null : reader.GetString(delByOrdinal),
                RetentionExpiresAt = reader.IsDBNull(retOrdinal) ? null : reader.GetDateTime(retOrdinal)
            });
        }

        return new PagedResult<TrashDocumentRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<IReadOnlyList<DocumentVersionRecord>> GetVersionsAsync(int documentId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_document_get_versions", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@documentId", SqlDbType.Int) { Value = documentId });

        var results = new List<DocumentVersionRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var notesOrdinal = reader.GetOrdinal("schange_notes");
            var uploaderOrdinal = reader.GetOrdinal("uploaded_by_name");
            results.Add(new DocumentVersionRecord
            {
                Id = reader.GetInt32(reader.GetOrdinal("uid")),
                VersionNumber = reader.GetInt32(reader.GetOrdinal("iversion_number")),
                FileSizeBytes = reader.GetInt64(reader.GetOrdinal("lfile_size_bytes")),
                ChangeNotes = reader.IsDBNull(notesOrdinal) ? null : reader.GetString(notesOrdinal),
                UploadedByName = reader.IsDBNull(uploaderOrdinal) ? null : reader.GetString(uploaderOrdinal),
                CreatedAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at"))
            });
        }

        return results;
    }

    public async Task<DashboardStatsRecord> GetDashboardStatsAsync(
        int? userId = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("dms.SP_DashboardCounts", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@UserId", SqlDbType.Int) { Value = (object?)userId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@FromDate", SqlDbType.Date) { Value = (object?)fromDate ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ToDate", SqlDbType.Date) { Value = (object?)toDate ?? DBNull.Value });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var jsonResult = new System.Text.StringBuilder();
        while (await reader.ReadAsync(ct))
        {
            jsonResult.Append(reader.GetString(0));
        }

        var jsonString = jsonResult.ToString();
        if (string.IsNullOrWhiteSpace(jsonString))
        {
            return new DashboardStatsRecord();
        }

        return System.Text.Json.JsonSerializer.Deserialize<DashboardStatsRecord>(jsonString) ?? new DashboardStatsRecord();
    }

    public async Task<PagedResult<AgencyCheckerItemRecord>> GetAgencyCheckerAvailableQueuePagedAsync(
        PaginationParams pagination, int? departmentId = null, string? searchText = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_AgencyChecker_GetPendingDocs]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iPage", SqlDbType.Int) { Value = pagination.Page });
        cmd.Parameters.Add(new SqlParameter("@iPageSize", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.NVarChar, 200) { Value = (object?)searchText ?? DBNull.Value });

        var sb = new System.Text.StringBuilder();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            sb.Append(reader.GetString(0));
        }

        var json = sb.ToString();
        if (string.IsNullOrWhiteSpace(json))
        {
            return PagedResult<AgencyCheckerItemRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var items = new List<AgencyCheckerItemRecord>();
        long totalCount = 0;

        foreach (var element in doc.RootElement.EnumerateArray())
        {
            if (totalCount == 0 && element.TryGetProperty("TotalCount", out var tc) && tc.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                totalCount = Convert.ToInt64(tc.GetDecimal());
            }

            long fileSizeBytes = 0;
            if (element.TryGetProperty("dFileSize", out var fs) && fs.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                fileSizeBytes = Convert.ToInt64(fs.GetDecimal());
            }

            decimal agingHours = 0;
            if (element.TryGetProperty("dAgingHours", out var ah) && ah.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                agingHours = ah.GetDecimal();
            }

            items.Add(new AgencyCheckerItemRecord
            {
                DocumentId = element.GetProperty("iDocId").GetInt32(),
                Title = element.TryGetProperty("sDocTitle", out var t) ? t.GetString() ?? "" : (element.TryGetProperty("sTitle", out var t2) ? t2.GetString() ?? "" : ""),
                Filename = element.TryGetProperty("sFileName", out var fn) ? fn.GetString() ?? "" : "",
                FileSizeBytes = fileSizeBytes,
                MimeType = element.TryGetProperty("sMimeType", out var mt) ? mt.GetString() ?? "" : "",
                StoragePath = element.TryGetProperty("sFilePath", out var fp) ? fp.GetString() ?? "" : "",
                BatchId = element.TryGetProperty("iBatchId", out var bi) && bi.ValueKind == System.Text.Json.JsonValueKind.Number ? bi.GetInt32() : null,
                BatchNumber = element.TryGetProperty("sBatchNumber", out var bn) ? bn.GetString() : null,
                DepartmentId = element.TryGetProperty("iDepartmentId", out var di) && di.ValueKind == System.Text.Json.JsonValueKind.Number ? di.GetInt32() : 0,
                DepartmentName = element.TryGetProperty("sDepartmentName", out var dn) ? dn.GetString() : null,
                ExpectedPageCount = element.TryGetProperty("iExpectedPageCount", out var ep) && ep.ValueKind == System.Text.Json.JsonValueKind.Number ? ep.GetInt32() : 1,
                ScannedPageCount = element.TryGetProperty("iScannedPageCount", out var sp) && sp.ValueKind == System.Text.Json.JsonValueKind.Number ? sp.GetInt32() : 1,
                DigitizationStatus = element.TryGetProperty("sStatus", out var st) ? st.GetString() ?? "Pending Agency Check" : "Pending Agency Check",
                ScannedByUserId = element.TryGetProperty("iScannedByUserId", out var su) && su.ValueKind == System.Text.Json.JsonValueKind.Number ? su.GetInt32() : 0,
                ScannedByUserName = element.TryGetProperty("sScannedByUserName", out var sn) ? sn.GetString() : null,
                ScannedAt = element.TryGetProperty("dtScannedAt", out var sa) && sa.ValueKind != System.Text.Json.JsonValueKind.Null && sa.ValueKind != System.Text.Json.JsonValueKind.Undefined ? sa.GetDateTime() : DateTime.UtcNow,
                AgingHours = agingHours,
                IsSlaBreached = element.TryGetProperty("bIsSlaBreached", out var sb2) && (sb2.ValueKind == System.Text.Json.JsonValueKind.True || (sb2.ValueKind == System.Text.Json.JsonValueKind.Number && sb2.GetInt32() == 1))
            });
        }

        return new PagedResult<AgencyCheckerItemRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<PagedResult<AgencyCheckerItemRecord>> GetAgencyCheckerMyBucketPagedAsync(
        int checkerUserId, PaginationParams pagination, string? searchText = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_AgencyChecker_GetMyBucketPaged]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });
        cmd.Parameters.Add(new SqlParameter("@iPage", SqlDbType.Int) { Value = pagination.Page });
        cmd.Parameters.Add(new SqlParameter("@iPageSize", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.NVarChar, 200) { Value = (object?)searchText ?? DBNull.Value });

        var sb = new System.Text.StringBuilder();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            sb.Append(reader.GetString(0));
        }

        var json = sb.ToString();
        if (string.IsNullOrWhiteSpace(json))
        {
            return PagedResult<AgencyCheckerItemRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var items = new List<AgencyCheckerItemRecord>();
        long totalCount = 0;

        foreach (var element in doc.RootElement.EnumerateArray())
        {
            if (totalCount == 0 && element.TryGetProperty("TotalCount", out var tc) && tc.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                totalCount = Convert.ToInt64(tc.GetDecimal());
            }

            long fileSizeBytes = 0;
            if (element.TryGetProperty("dFileSize", out var fs) && fs.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                fileSizeBytes = Convert.ToInt64(fs.GetDecimal());
            }

            decimal agingHours = 0;
            if (element.TryGetProperty("dAgingHours", out var ah) && ah.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                agingHours = ah.GetDecimal();
            }

            items.Add(new AgencyCheckerItemRecord
            {
                DocumentId = element.GetProperty("iDocId").GetInt32(),
                Title = element.TryGetProperty("sDocTitle", out var t) ? t.GetString() ?? "" : (element.TryGetProperty("sTitle", out var t2) ? t2.GetString() ?? "" : ""),
                Filename = element.TryGetProperty("sFileName", out var fn) ? fn.GetString() ?? "" : "",
                FileSizeBytes = fileSizeBytes,
                MimeType = element.TryGetProperty("sMimeType", out var mt) ? mt.GetString() ?? "" : "",
                StoragePath = element.TryGetProperty("sFilePath", out var fp) ? fp.GetString() ?? "" : "",
                BatchId = element.TryGetProperty("iBatchId", out var bi) && bi.ValueKind == System.Text.Json.JsonValueKind.Number ? bi.GetInt32() : null,
                BatchNumber = element.TryGetProperty("sBatchNumber", out var bn) ? bn.GetString() : null,
                DepartmentId = element.TryGetProperty("iDepartmentId", out var di) && di.ValueKind == System.Text.Json.JsonValueKind.Number ? di.GetInt32() : 0,
                DepartmentName = element.TryGetProperty("sDepartmentName", out var dn) ? dn.GetString() : null,
                ExpectedPageCount = element.TryGetProperty("iExpectedPageCount", out var ep) && ep.ValueKind == System.Text.Json.JsonValueKind.Number ? ep.GetInt32() : 1,
                ScannedPageCount = element.TryGetProperty("iScannedPageCount", out var sp) && sp.ValueKind == System.Text.Json.JsonValueKind.Number ? sp.GetInt32() : 1,
                DigitizationStatus = element.TryGetProperty("sStatus", out var st) ? st.GetString() ?? "Under Agency Review" : "Under Agency Review",
                AssignedCheckerId = element.TryGetProperty("iAssignedCheckerId", out var ac) && ac.ValueKind == System.Text.Json.JsonValueKind.Number ? ac.GetInt32() : null,
                ClaimedAt = element.TryGetProperty("dtClaimedAt", out var ca) && ca.ValueKind != System.Text.Json.JsonValueKind.Null && ca.ValueKind != System.Text.Json.JsonValueKind.Undefined ? ca.GetDateTime() : null,
                ScannedByUserId = element.TryGetProperty("iScannedByUserId", out var su) && su.ValueKind == System.Text.Json.JsonValueKind.Number ? su.GetInt32() : 0,
                ScannedByUserName = element.TryGetProperty("sScannedByUserName", out var sn) ? sn.GetString() : null,
                ScannedAt = element.TryGetProperty("dtScannedAt", out var sa) && sa.ValueKind != System.Text.Json.JsonValueKind.Null && sa.ValueKind != System.Text.Json.JsonValueKind.Undefined ? sa.GetDateTime() : DateTime.UtcNow,
                AgingHours = agingHours,
                IsSlaBreached = element.TryGetProperty("bIsSlaBreached", out var sb2) && (sb2.ValueKind == System.Text.Json.JsonValueKind.True || (sb2.ValueKind == System.Text.Json.JsonValueKind.Number && sb2.GetInt32() == 1))
            });
        }

        return new PagedResult<AgencyCheckerItemRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<bool> ClaimDocumentForAgencyCheckerAsync(int documentId, int checkerUserId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_AgencyChecker_ClaimDocument]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });

        var result = await cmd.ExecuteScalarAsync(ct);
        var rowsAffected = Convert.ToInt32(result);
        return rowsAffected > 0;
    }

    public async Task ReviewDocumentByAgencyCheckerAsync(
        int documentId, int checkerUserId, string decision,
        bool isLegible, bool isPageCountMatched, bool isMarginAligned, bool isComplete,
        string? rejectionCategory, string? remarks, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_AgencyChecker_ReviewDocument]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        var cleanRejectionCategory = string.IsNullOrWhiteSpace(rejectionCategory) ? null : rejectionCategory.Trim();
        var cleanRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();

        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });
        cmd.Parameters.Add(new SqlParameter("@sDecision", SqlDbType.NVarChar, 20) { Value = decision });
        cmd.Parameters.Add(new SqlParameter("@bIsLegible", SqlDbType.Bit) { Value = isLegible });
        cmd.Parameters.Add(new SqlParameter("@bIsPageCountMatched", SqlDbType.Bit) { Value = isPageCountMatched });
        cmd.Parameters.Add(new SqlParameter("@bIsMarginAligned", SqlDbType.Bit) { Value = isMarginAligned });
        cmd.Parameters.Add(new SqlParameter("@bIsComplete", SqlDbType.Bit) { Value = isComplete });
        cmd.Parameters.Add(new SqlParameter("@sRejectionCategory", SqlDbType.NVarChar, 100) { Value = (object?)cleanRejectionCategory ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sRemarks", SqlDbType.NVarChar, -1) { Value = (object?)cleanRemarks ?? DBNull.Value });

        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> SubmitToQcAsync(int documentId, int userId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_Maker_SubmitToQulitychecker]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = userId });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            var codeOrdinal = reader.GetOrdinal("StatusCode");
            return reader.GetInt32(codeOrdinal) == 200;
        }

        return true;
    }

    public async Task<AgencyCheckerMetricsRecord> GetAgencyCheckerMetricsAsync(int checkerUserId, DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_AgencyChecker_GetDashboardCounts]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });
        if (fromDate.HasValue || toDate.HasValue)
        {
            cmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
        }

        SqlDataReader reader;
        try
        {
            reader = await cmd.ExecuteReaderAsync(ct);
        }
        catch (SqlException ex) when (ex.Number == 8144)
        {
            // Old SP in DB: retry with only checkerUserId
            await using var retryCmd = new SqlCommand("[dms].[sp_AgencyChecker_GetDashboardCounts]", (SqlConnection)connection);
            retryCmd.CommandType = CommandType.StoredProcedure;
            retryCmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });
            reader = await retryCmd.ExecuteReaderAsync(ct);
        }

        var sb = new System.Text.StringBuilder();
        while (await reader.ReadAsync(ct))
        {
            sb.Append(reader.GetString(0));
        }
        await reader.CloseAsync();

        var json = sb.ToString();
        if (string.IsNullOrWhiteSpace(json))
        {
            return new AgencyCheckerMetricsRecord();
        }

        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;

        var availableQueueCount = root.TryGetProperty("PendingCount", out var p) ? p.GetInt32() : 0;
        var availableQueuePages = root.TryGetProperty("PendingPages", out var pp) ? pp.GetInt32() : 0;
        var myBucketCount = root.TryGetProperty("MyBucketCount", out var m) ? m.GetInt32() : 0;
        var myBucketPages = root.TryGetProperty("MyBucketPages", out var mp) ? mp.GetInt32() : 0;
        var approvedTodayCount = root.TryGetProperty("ApprovedTodayCount", out var a) ? a.GetInt32() : 0;
        var approvedTodayPages = root.TryGetProperty("ApprovedTodayPages", out var ap) ? ap.GetInt32() : 0;
        var rejectedTodayCount = root.TryGetProperty("RejectedTodayCount", out var r) ? r.GetInt32() : 0;
        var rejectedTodayPages = root.TryGetProperty("RejectedTodayPages", out var rp) ? rp.GetInt32() : 0;

        // Resilient fallback: If SP was not yet migrated and returned 0 for pages while documents exist
        if (availableQueuePages == 0 && (availableQueueCount > 0 || myBucketCount > 0))
        {
            try
            {
                await using var fallbackCmd = new SqlCommand(@"
                    SELECT
                        ISNULL(SUM(CASE WHEN (d.sDigitizationStatus = 'Pending Agency Check' OR d.iStatusId = 20) AND d.iAssignedCheckerId IS NULL THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS PendingPages,
                        ISNULL(SUM(CASE WHEN (@checkerId IS NOT NULL AND d.iAssignedCheckerId = @checkerId AND (d.sDigitizationStatus = 'Under Agency Review' OR d.iStatusId = 21)) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS MyBucketPages
                    FROM [dms].[Documents] d
                    WHERE d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                      AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate)
                      AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))", (SqlConnection)connection);
                fallbackCmd.Parameters.Add(new SqlParameter("@checkerId", SqlDbType.Int) { Value = checkerUserId });
                fallbackCmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
                fallbackCmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });

                await using var fbReader = await fallbackCmd.ExecuteReaderAsync(ct);
                if (await fbReader.ReadAsync(ct))
                {
                    availableQueuePages = fbReader.GetInt32(0);
                    myBucketPages = fbReader.GetInt32(1);
                }
            }
            catch
            {
                // Graceful fallback
            }
        }

        return new AgencyCheckerMetricsRecord
        {
            AvailableQueueCount = availableQueueCount,
            AvailableQueuePages = availableQueuePages,
            MyBucketCount = myBucketCount,
            MyBucketPages = myBucketPages,
            ApprovedTodayCount = approvedTodayCount,
            ApprovedTodayPages = approvedTodayPages,
            RejectedTodayCount = rejectedTodayCount,
            RejectedTodayPages = rejectedTodayPages
        };
    }

    public async Task<MakerMetricsRecord> GetMakerMetricsAsync(int makerUserId, DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        // 1. Get counts from stored procedure
        await using var cmd = new SqlCommand("[dms].[sp_MakerGetDashboardCounts]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iMakerUserId", SqlDbType.Int) { Value = makerUserId });
        if (fromDate.HasValue || toDate.HasValue)
        {
            cmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
        }

        SqlDataReader reader;
        try
        {
            reader = await cmd.ExecuteReaderAsync(ct);
        }
        catch (SqlException ex) when (ex.Number == 8144)
        {
            // Old SP in DB: retry with only makerUserId
            await using var retryCmd = new SqlCommand("[dms].[sp_MakerGetDashboardCounts]", (SqlConnection)connection);
            retryCmd.CommandType = CommandType.StoredProcedure;
            retryCmd.Parameters.Add(new SqlParameter("@iMakerUserId", SqlDbType.Int) { Value = makerUserId });
            reader = await retryCmd.ExecuteReaderAsync(ct);
        }
        var sb = new System.Text.StringBuilder();
        while (await reader.ReadAsync(ct))
        {
            sb.Append(reader.GetString(0));
        }
        await reader.CloseAsync();

        var myTotalUploaded = 0;
        var uploadedByMeToday = 0;
        var myTotalPages = 0;
        var myPagesToday = 0;
        var totalUploadedAllMakers = 0;
        var totalPagesAllMakers = 0;
        var pendingAtChecker = 0;
        var pendingPagesAtChecker = 0;
        var approvedCount = 0;
        var approvedPages = 0;
        var rejectedCount = 0;
        var rejectedPages = 0;

        var json = sb.ToString();
        if (!string.IsNullOrWhiteSpace(json))
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            myTotalUploaded = root.TryGetProperty("MyTotalUploaded", out var p1) ? p1.GetInt32() : 0;
            uploadedByMeToday = root.TryGetProperty("UploadedByMeToday", out var p2) ? p2.GetInt32() : 0;
            myTotalPages = root.TryGetProperty("MyTotalPages", out var pt1) ? pt1.GetInt32() : 0;
            myPagesToday = root.TryGetProperty("MyPagesToday", out var pt2) ? pt2.GetInt32() : 0;
            totalUploadedAllMakers = root.TryGetProperty("TotalUploadedAllMakers", out var p3) ? p3.GetInt32() : 0;
            totalPagesAllMakers = root.TryGetProperty("TotalPagesAllMakers", out var pt3) ? pt3.GetInt32() : 0;
            pendingAtChecker = root.TryGetProperty("PendingAtChecker", out var p4) ? p4.GetInt32() : 0;
            pendingPagesAtChecker = root.TryGetProperty("PendingPagesAtChecker", out var pt4) ? pt4.GetInt32() : 0;
            approvedCount = root.TryGetProperty("ApprovedCount", out var p5) ? p5.GetInt32() : 0;
            approvedPages = root.TryGetProperty("ApprovedPages", out var pt5) ? pt5.GetInt32() : 0;
            rejectedCount = root.TryGetProperty("RejectedCount", out var p6) ? p6.GetInt32() : 0;
            rejectedPages = root.TryGetProperty("RejectedPages", out var pt6) ? pt6.GetInt32() : 0;
        }

        // Resilient fallback: If SP does not yet project page counts, calculate directly from Documents table
        if (myTotalUploaded > 0 && myTotalPages == 0)
        {
            try
            {
                var todayStart = DateTimeOffset.UtcNow.Date;
                await using var pageCmd = new SqlCommand(@"
                    SELECT 
                        ISNULL(SUM(CASE WHEN (@makerUserId IS NULL OR d.iCreatedBy = @makerUserId OR d.iUploadedBy = @makerUserId) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS MyTotalPages,
                        ISNULL(SUM(CASE WHEN (@makerUserId IS NULL OR d.iCreatedBy = @makerUserId OR d.iUploadedBy = @makerUserId) AND d.dtCreatedDate >= @todayStart THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS MyPagesToday,
                        ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS TotalPagesAllMakers,
                        ISNULL(SUM(CASE WHEN (@makerUserId IS NULL OR d.iCreatedBy = @makerUserId OR d.iUploadedBy = @makerUserId) AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.iStatusId = 20) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS PendingPagesAtChecker,
                        ISNULL(SUM(CASE WHEN (@makerUserId IS NULL OR d.iCreatedBy = @makerUserId OR d.iUploadedBy = @makerUserId) AND (s.sStatus IN ('Pending Department Check', 'Approved', 'Under Department Review') OR d.sDigitizationStatus IN ('Pending Department Check', 'Approved', 'Under Department Review')) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS ApprovedPages,
                        ISNULL(SUM(CASE WHEN (@makerUserId IS NULL OR d.iCreatedBy = @makerUserId OR d.iUploadedBy = @makerUserId) AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS RejectedPages
                    FROM [dms].[Documents] d
                    LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
                    WHERE d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                      AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate)
                      AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))", (SqlConnection)connection);
                pageCmd.Parameters.Add(new SqlParameter("@makerUserId", SqlDbType.Int) { Value = (object)makerUserId ?? DBNull.Value });
                pageCmd.Parameters.Add(new SqlParameter("@todayStart", SqlDbType.DateTimeOffset) { Value = todayStart });
                pageCmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
                pageCmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });

                await using var pageReader = await pageCmd.ExecuteReaderAsync(ct);
                if (await pageReader.ReadAsync(ct))
                {
                    myTotalPages = pageReader.GetInt32(0);
                    myPagesToday = pageReader.GetInt32(1);
                    totalPagesAllMakers = pageReader.GetInt32(2);
                    pendingPagesAtChecker = pageReader.GetInt32(3);
                    approvedPages = pageReader.GetInt32(4);
                    rejectedPages = pageReader.GetInt32(5);
                }
            }
            catch
            {
                // Fallback gracefully
            }
        }

        // 2. Get category distribution
        var categoryList = new List<MakerCategoryDistributionRecord>();
        try
        {
            await using var catCmd = new SqlCommand("[dms].[sp_MakerGetCategoryDistribution]", (SqlConnection)connection);
            catCmd.CommandType = CommandType.StoredProcedure;
            catCmd.Parameters.Add(new SqlParameter("@iMakerUserId", SqlDbType.Int) { Value = makerUserId });

            await using var catReader = await catCmd.ExecuteReaderAsync(ct);
            var catSb = new System.Text.StringBuilder();
            while (await catReader.ReadAsync(ct))
            {
                catSb.Append(catReader.GetString(0));
            }

            var catJson = catSb.ToString();
            if (!string.IsNullOrWhiteSpace(catJson))
            {
                using var catDoc = System.Text.Json.JsonDocument.Parse(catJson);
                foreach (var el in catDoc.RootElement.EnumerateArray())
                {
                    var catName = el.TryGetProperty("CategoryName", out var cn) ? cn.GetString() ?? "General" : "General";
                    var count = el.TryGetProperty("DocumentCount", out var dc) ? dc.GetInt32() : 0;
                    categoryList.Add(new MakerCategoryDistributionRecord(catName, count));
                }
            }
        }
        catch
        {
            // Fallback gracefully
        }

        return new MakerMetricsRecord
        {
            MyTotalUploaded = myTotalUploaded,
            UploadedByMeToday = uploadedByMeToday,
            MyTotalPages = myTotalPages,
            MyPagesToday = myPagesToday,
            TotalUploadedAllMakers = totalUploadedAllMakers,
            TotalPagesAllMakers = totalPagesAllMakers,
            PendingAtChecker = pendingAtChecker,
            PendingPagesAtChecker = pendingPagesAtChecker,
            ApprovedCount = approvedCount,
            ApprovedPages = approvedPages,
            RejectedCount = rejectedCount,
            RejectedPages = rejectedPages,
            CategoryDistribution = categoryList
        };
    }

    private static AgencyCheckerItemRecord MapAgencyCheckerItem(DbDataReader reader)
    {
        return new AgencyCheckerItemRecord
        {
            DocumentId = reader.GetInt32(reader.GetOrdinal("iDocId")),
            Title = reader.GetString(reader.GetOrdinal("sDocTitle")),
            Filename = reader.GetString(reader.GetOrdinal("sFileName")),
            FileSizeBytes = Convert.ToInt64(reader.GetValue(reader.GetOrdinal("dFileSize"))),
            MimeType = reader.GetString(reader.GetOrdinal("sMimeType")),
            StoragePath = reader.GetString(reader.GetOrdinal("sFilePath")),
            BatchId = GetNullableInt(reader, "iBatchId"),
            BatchNumber = GetNullableString(reader, "sBatchNumber"),
            DepartmentId = reader.GetInt32(reader.GetOrdinal("iDepartmentId")),
            DepartmentName = GetNullableString(reader, "sDepartmentName"),
            ExpectedPageCount = GetNullableInt(reader, "iExpectedPageCount") ?? 1,
            ScannedPageCount = GetNullableInt(reader, "iScannedPageCount") ?? 1,
            DigitizationStatus = GetNullableString(reader, "sStatus") ?? GetNullableString(reader, "sDigitizationStatus") ?? "Pending Agency Check",
            AssignedCheckerId = GetNullableInt(reader, "iAssignedCheckerId"),
            ClaimedAt = reader.IsDBNull(reader.GetOrdinal("dtClaimedAt")) ? null : reader.GetDateTime(reader.GetOrdinal("dtClaimedAt")),
            ScannedByUserId = reader.GetInt32(reader.GetOrdinal("iScannedByUserId")),
            ScannedByUserName = GetNullableString(reader, "sScannedByUserName"),
            ScannedAt = reader.GetDateTime(reader.GetOrdinal("dtScannedAt")),
            QcSubmittedAt = reader.IsDBNull(reader.GetOrdinal("dtQcSubmittedAt")) ? null : reader.GetDateTime(reader.GetOrdinal("dtQcSubmittedAt")),
            QcSlaDeadline = reader.IsDBNull(reader.GetOrdinal("dtQcSlaDeadline")) ? null : reader.GetDateTime(reader.GetOrdinal("dtQcSlaDeadline")),
            AgingHours = reader.GetDecimal(reader.GetOrdinal("dAgingHours")),
            IsSlaBreached = reader.GetBoolean(reader.GetOrdinal("bIsSlaBreached"))
        };
    }

    private static DocumentRecord MapDocumentRecord(DbDataReader reader)
    {
        var id = GetNullableInt(reader, "iDocId") ?? 0;
        var title = GetNullableString(reader, "sDocTitle") ?? string.Empty;
        var titlePa = GetNullableString(reader, "sDocTitlePa");
        var filename = GetNullableString(reader, "sFileName") ?? string.Empty;
        var ext = GetNullableString(reader, "sFileExtension") ?? string.Empty;
        var size = GetNullableLong(reader, "dFileSize");
        if (size == 0L) size = GetNullableLong(reader, "lFileSizeBytes");
        var mime = GetNullableString(reader, "sMimeType") ?? string.Empty;
        var storageKey = GetNullableString(reader, "sStorageKey") ?? string.Empty;
        var encKey = GetNullableString(reader, "sEncryptionKeyId") ?? string.Empty;

        return new DocumentRecord
        {
            Id = id,
            Title = title,
            TitlePa = titlePa,
            Filename = filename,
            FileExtension = ext,
            FileSizeBytes = size,
            MimeType = mime,
            StorageKey = storageKey,
            EncryptionKeyId = encKey,
            CategoryId = GetNullableInt(reader, "iCategoryId"),
            DepartmentId = GetNullableInt(reader, "iDepartmentId") ?? 0,
            ZoneId = GetNullableInt(reader, "iZoneId") ?? 0,
            WardId = GetNullableInt(reader, "iWardId"),
            UploadedBy = GetNullableInt(reader, "iUploadedBy") ?? 0,
            AssignedCheckerId = GetNullableInt(reader, "iAssignedCheckerId"),
            Description = GetNullableString(reader, "sDescription"),
            ExtractedText = GetNullableString(reader, "sExtractedText"),
            OcrLanguage = GetNullableString(reader, "sOCRLanguage"),
            OcrConfidence = GetNullableDecimal(reader, "dOCRConfidence"),
            AiClassification = GetNullableString(reader, "sAIClassification"),
            AiConfidence = GetNullableDecimal(reader, "dAIConfidence"),
            Status = GetNullableString(reader, "iStatusId") ?? GetNullableInt(reader, "iStatusId")?.ToString() ?? "1",
            FileHash = GetNullableString(reader, "sFileHash"),
            FileNumber = GetNullableString(reader, "sFileNumber"),
            DocIndexId = GetNullableInt(reader, "iDocIndexId"),
            DigitizationStatus = GetNullableString(reader, "sDigitizationStatus"),
            TotalPages = GetNullableInt(reader, "iTotalPages") ?? GetNullableInt(reader, "iExpectedPageCount"),
            ProcessedPages = GetNullableInt(reader, "iProcessedPages") ?? GetNullableInt(reader, "iScannedPageCount"),
            IsDeleted = GetNullableBool(reader, "bIsDeleted"),
            DeletedAt = GetNullableDateTime(reader, "dtDeletedAt"),
            DeletedBy = GetNullableInt(reader, "iDeletedBy"),
            RetentionExpiresAt = GetNullableDateTime(reader, "dtRetentionExpiresAt"),
            Version = GetNullableInt(reader, "iVersion") ?? 1,
            CreatedAt = GetNullableDateTime(reader, "dtCreatedDate") ?? DateTime.UtcNow,
            UpdatedAt = GetNullableDateTime(reader, "dtUpdatedAt") ?? DateTime.UtcNow
        };
    }


    public async Task<PagedResult<AgencyCheckerItemRecord>> GetDeptAdminPendingQueuePagedAsync(
        PaginationParams pagination, int? departmentId, string? searchText,
        int? zoneId = null, int? categoryId = null, int? wardId = null, bool onlyUnmappedBlock = false, int? adminUserId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptAdmin_GetPendingQueuePaged]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iPage", SqlDbType.Int) { Value = pagination.Page });
        cmd.Parameters.Add(new SqlParameter("@iPageSize", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.NVarChar, 200) { Value = (object?)searchText ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = (object?)wardId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@bOnlyUnmappedBlock", SqlDbType.Bit) { Value = onlyUnmappedBlock });
        cmd.Parameters.Add(new SqlParameter("@iAdminUserId", SqlDbType.Int) { Value = (object?)adminUserId ?? DBNull.Value });

        return await ReadPagedCheckerItemsJsonAsync(cmd, pagination, "Pending Department Check", ct);
    }

    public async Task<IReadOnlyList<DepartmentCheckerRecord>> GetDepartmentCheckersAsync(
        int? departmentId, int? zoneId = null, int? adminUserId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptAdmin_GetDepartmentCheckers]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iAdminUserId", SqlDbType.Int) { Value = (object?)adminUserId ?? DBNull.Value });

        var results = new List<DepartmentCheckerRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new DepartmentCheckerRecord(
                Id: reader.GetInt32(reader.GetOrdinal("id")),
                FullName: reader.GetString(reader.GetOrdinal("fullName")),
                Email: reader.GetString(reader.GetOrdinal("email")),
                RoleName: reader.GetString(reader.GetOrdinal("roleName")),
                DepartmentName: GetNullableString(reader, "departmentName"),
                ZoneId: GetNullableInt(reader, "zoneId"),
                ZoneName: GetNullableString(reader, "zoneName"),
                AssignedBlockCount: GetNullableInt(reader, "assignedBlockCount") ?? 0,
                AssignedBlockNames: GetNullableString(reader, "assignedBlockNames")
            ));
        }

        return results;
    }

    public async Task<IReadOnlyList<ZoneBlockAssignmentRecord>> GetZoneBlocksWithAssignmentsAsync(
        int? zoneId = null, int? adminUserId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptAdmin_GetZoneBlocksWithAssignments]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iAdminUserId", SqlDbType.Int) { Value = (object?)adminUserId ?? DBNull.Value });

        var results = new List<ZoneBlockAssignmentRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var assignedAtOrdinal = reader.GetOrdinal("assignedAt");

        while (await reader.ReadAsync(ct))
        {
            results.Add(new ZoneBlockAssignmentRecord(
                WardId: reader.GetInt32(reader.GetOrdinal("wardId")),
                WardName: reader.GetString(reader.GetOrdinal("wardName")),
                WardNumber: reader.GetInt32(reader.GetOrdinal("wardNumber")),
                ZoneId: reader.GetInt32(reader.GetOrdinal("zoneId")),
                ZoneName: reader.GetString(reader.GetOrdinal("zoneName")),
                AssignedCheckerId: GetNullableInt(reader, "assignedCheckerId"),
                AssignedCheckerName: GetNullableString(reader, "assignedCheckerName"),
                AssignedCheckerEmail: GetNullableString(reader, "assignedCheckerEmail"),
                AssignedAt: reader.IsDBNull(assignedAtOrdinal) ? null : reader.GetDateTimeOffset(assignedAtOrdinal),
                PendingDocumentCount: GetNullableInt(reader, "pendingDocumentCount") ?? 0
            ));
        }

        return results;
    }

    public async Task<int> AssignBlocksToCheckerAsync(
        int checkerUserId, IReadOnlyList<int> wardIds, int adminUserId, int? zoneId = null, bool replaceCheckerBlocks = true, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptAdmin_AssignBlocksToChecker]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        var csv = string.Join(",", wardIds.Distinct());
        cmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });
        cmd.Parameters.Add(new SqlParameter("@sWardIdsCsv", SqlDbType.NVarChar, -1) { Value = string.IsNullOrWhiteSpace(csv) ? DBNull.Value : csv });
        cmd.Parameters.Add(new SqlParameter("@iAdminUserId", SqlDbType.Int) { Value = adminUserId });
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@bReplaceCheckerBlocks", SqlDbType.Bit) { Value = replaceCheckerBlocks });

        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null || result == DBNull.Value ? 0 : Convert.ToInt32(result);
    }

    public async Task<bool> UnassignBlockAsync(
        int wardId, int adminUserId, int? zoneId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptAdmin_UnassignBlock]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = wardId });
        cmd.Parameters.Add(new SqlParameter("@iAdminUserId", SqlDbType.Int) { Value = adminUserId });
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return result is not null && result != DBNull.Value && Convert.ToInt32(result) > 0;
    }

    public async Task<bool> BackfillDocumentBlockAsync(
        int documentId, int zoneId, int wardId, int adminUserId, int? adminZoneId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptAdmin_BackfillDocumentBlock]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = zoneId });
        cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = wardId });
        cmd.Parameters.Add(new SqlParameter("@iAdminUserId", SqlDbType.Int) { Value = adminUserId });
        cmd.Parameters.Add(new SqlParameter("@iAdminZoneId", SqlDbType.Int) { Value = (object?)adminZoneId ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        return result is not null && result != DBNull.Value && Convert.ToInt32(result) > 0;
    }

    public async Task<bool> AssignDeptCheckerAsync(int documentId, int deptCheckerUserId, int adminUserId, string? remarks, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptAdmin_AssignDeptChecker]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@iDeptCheckerUserId", SqlDbType.Int) { Value = deptCheckerUserId });
        cmd.Parameters.Add(new SqlParameter("@iAdminUserId", SqlDbType.Int) { Value = adminUserId });
        cmd.Parameters.Add(new SqlParameter("@sRemarks", SqlDbType.NVarChar, -1) { Value = (object?)remarks ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        var rows = Convert.ToInt32(result);
        return rows > 0;
    }

    public async Task<PagedResult<AgencyCheckerItemRecord>> GetDeptCheckerMyQueuePagedAsync(
        int checkerUserId, PaginationParams pagination, string? searchText = null,
        int? departmentId = null, int? categoryId = null, int? wardId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptChecker_GetMyQueuePaged]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });
        cmd.Parameters.Add(new SqlParameter("@iPage", SqlDbType.Int) { Value = pagination.Page });
        cmd.Parameters.Add(new SqlParameter("@iPageSize", SqlDbType.Int) { Value = pagination.PageSize });
        cmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.NVarChar, 200) { Value = (object?)searchText ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = (object?)wardId ?? DBNull.Value });

        return await ReadPagedCheckerItemsJsonAsync(cmd, pagination, "Pending Department Check", ct);
    }

    public async Task<IReadOnlyList<CheckerAssignedBlockRecord>> GetDeptCheckerAssignedBlocksAsync(
        int checkerUserId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptChecker_GetMyAssignedBlocks]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });

        var results = new List<CheckerAssignedBlockRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var assignedAtOrdinal = reader.GetOrdinal("assignedAt");

        while (await reader.ReadAsync(ct))
        {
            results.Add(new CheckerAssignedBlockRecord(
                WardId: reader.GetInt32(reader.GetOrdinal("wardId")),
                WardName: reader.GetString(reader.GetOrdinal("wardName")),
                WardNumber: reader.GetInt32(reader.GetOrdinal("wardNumber")),
                ZoneId: reader.GetInt32(reader.GetOrdinal("zoneId")),
                ZoneName: reader.GetString(reader.GetOrdinal("zoneName")),
                AssignedAt: reader.IsDBNull(assignedAtOrdinal) ? DateTimeOffset.UtcNow : reader.GetDateTimeOffset(assignedAtOrdinal),
                PendingDocumentCount: GetNullableInt(reader, "pendingDocumentCount") ?? 0
            ));
        }

        return results;
    }

    private static async Task<PagedResult<AgencyCheckerItemRecord>> ReadPagedCheckerItemsJsonAsync(
        SqlCommand cmd, PaginationParams pagination, string defaultStatus, CancellationToken ct)
    {
        var sb = new System.Text.StringBuilder();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (!reader.IsDBNull(0))
            {
                sb.Append(reader.GetString(0));
            }
        }

        var json = sb.ToString();
        if (string.IsNullOrWhiteSpace(json))
        {
            return PagedResult<AgencyCheckerItemRecord>.Empty(pagination.Page, pagination.PageSize);
        }

        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var items = new List<AgencyCheckerItemRecord>();
        long totalCount = 0;

        foreach (var element in doc.RootElement.EnumerateArray())
        {
            if (totalCount == 0 && element.TryGetProperty("TotalCount", out var tc) && tc.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                totalCount = tc.GetInt64();
            }

            var dFileSize = element.TryGetProperty("dFileSize", out var fs) && fs.ValueKind == System.Text.Json.JsonValueKind.Number
                ? Convert.ToInt64(fs.GetDecimal()) : 0;
            var dAgingHours = element.TryGetProperty("dAgingHours", out var ah) && ah.ValueKind == System.Text.Json.JsonValueKind.Number
                ? ah.GetDecimal() : 0m;

            items.Add(new AgencyCheckerItemRecord
            {
                DocumentId = element.GetProperty("iDocId").GetInt32(),
                Title = element.TryGetProperty("sDocTitle", out var dt) ? dt.GetString() ?? string.Empty : string.Empty,
                Filename = element.TryGetProperty("sFileName", out var fn) ? fn.GetString() ?? string.Empty : string.Empty,
                FileNumber = element.TryGetProperty("sFileNumber", out var fnum) ? fnum.GetString() : null,
                FileSizeBytes = dFileSize,
                MimeType = element.TryGetProperty("sMimeType", out var mt) ? mt.GetString() ?? string.Empty : string.Empty,
                StoragePath = element.TryGetProperty("sFilePath", out var fp) ? fp.GetString() ?? string.Empty : string.Empty,
                BatchId = element.TryGetProperty("iBatchId", out var bi) && bi.ValueKind == System.Text.Json.JsonValueKind.Number ? bi.GetInt32() : null,
                BatchNumber = element.TryGetProperty("sBatchNumber", out var bn) ? bn.GetString() : null,
                DepartmentId = element.TryGetProperty("iDepartmentId", out var dep) && dep.ValueKind == System.Text.Json.JsonValueKind.Number ? dep.GetInt32() : 0,
                DepartmentName = element.TryGetProperty("sDepartmentName", out var dn) ? dn.GetString() : null,
                CategoryId = element.TryGetProperty("iCategoryId", out var catId) && catId.ValueKind == System.Text.Json.JsonValueKind.Number ? catId.GetInt32() : null,
                CategoryName = element.TryGetProperty("sCategoryName", out var catName) ? catName.GetString() : null,
                ZoneId = element.TryGetProperty("iZoneId", out var zId) && zId.ValueKind == System.Text.Json.JsonValueKind.Number ? zId.GetInt32() : null,
                ZoneName = element.TryGetProperty("sZoneName", out var zName) ? zName.GetString() : null,
                WardId = element.TryGetProperty("iWardId", out var wId) && wId.ValueKind == System.Text.Json.JsonValueKind.Number ? wId.GetInt32() : null,
                BlockName = element.TryGetProperty("sBlockName", out var bName) ? bName.GetString() : null,
                ExpectedPageCount = element.TryGetProperty("iExpectedPageCount", out var ep) && ep.ValueKind == System.Text.Json.JsonValueKind.Number ? ep.GetInt32() : 0,
                ScannedPageCount = element.TryGetProperty("iScannedPageCount", out var sp) && sp.ValueKind == System.Text.Json.JsonValueKind.Number ? sp.GetInt32() : 0,
                DigitizationStatus = element.TryGetProperty("sStatus", out var st) ? st.GetString() ?? defaultStatus : defaultStatus,
                AssignedCheckerId = element.TryGetProperty("iAssignedCheckerId", out var ac) && ac.ValueKind == System.Text.Json.JsonValueKind.Number ? ac.GetInt32() : null,
                AssignedCheckerName = element.TryGetProperty("sAssignedCheckerName", out var acn) ? acn.GetString() : null,
                ClaimedAt = element.TryGetProperty("dtClaimedAt", out var ca) && ca.ValueKind == System.Text.Json.JsonValueKind.String ? ca.GetDateTime() : null,
                ScannedByUserId = element.TryGetProperty("iScannedByUserId", out var sbui) && sbui.ValueKind == System.Text.Json.JsonValueKind.Number ? sbui.GetInt32() : 0,
                ScannedByUserName = element.TryGetProperty("sScannedByUserName", out var sbun) ? sbun.GetString() : null,
                ScannedAt = element.TryGetProperty("dtScannedAt", out var sa) && sa.ValueKind == System.Text.Json.JsonValueKind.String ? sa.GetDateTime() : DateTime.UtcNow,
                AgingHours = dAgingHours,
                IsSlaBreached = false
            });
        }

        return new PagedResult<AgencyCheckerItemRecord>(items, totalCount, pagination.Page, pagination.PageSize);
    }

    public async Task<bool> ReviewDeptCheckerDocumentAsync(
        int documentId, int checkerUserId, string action, string? remarks = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DeptChecker_ReviewDocument]", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = documentId });
        cmd.Parameters.Add(new SqlParameter("@iCheckerUserId", SqlDbType.Int) { Value = checkerUserId });
        cmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.NVarChar, 20) { Value = action });
        cmd.Parameters.Add(new SqlParameter("@sRemarks", SqlDbType.NVarChar, -1) { Value = (object?)remarks ?? DBNull.Value });

        var result = await cmd.ExecuteScalarAsync(ct);
        var rows = Convert.ToInt32(result);
        return rows > 0;
    }

    private static string? GetNullableString(DbDataReader reader, string columnName)
    {
        try
        {
            var ordinal = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
        }
        catch
        {
            return null;
        }
    }

    private static int? GetNullableInt(DbDataReader reader, string columnName)
    {
        try
        {
            var ordinal = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
        }
        catch
        {
            return null;
        }
    }

    private static long GetNullableLong(DbDataReader reader, string columnName)
    {
        try
        {
            var ordinal = reader.GetOrdinal(columnName);
            if (reader.IsDBNull(ordinal)) return 0L;
            var val = reader.GetValue(ordinal);
            return Convert.ToInt64(val);
        }
        catch
        {
            return 0L;
        }
    }

    private static decimal? GetNullableDecimal(DbDataReader reader, string columnName)
    {
        try
        {
            var ordinal = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ordinal) ? null : reader.GetDecimal(ordinal);
        }
        catch
        {
            return null;
        }
    }

    private static DateTime? GetNullableDateTime(DbDataReader reader, string columnName)
    {
        try
        {
            var ordinal = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);
        }
        catch
        {
            return null;
        }
    }

    private static bool GetNullableBool(DbDataReader reader, string columnName, bool defaultValue = false)
    {
        try
        {
            var ordinal = reader.GetOrdinal(columnName);
            return !reader.IsDBNull(ordinal) && reader.GetBoolean(ordinal);
        }
        catch
        {
            return defaultValue;
        }
    }

    public async Task<IReadOnlyList<AdminUserProductivityRecord>> GetAdminUserProductivityReportAsync(
        DateTime? fromDate, DateTime? toDate, int? userId, int? roleId, int? departmentId, int? zoneId, bool? isActive, string? searchText,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_Admin_GetUserProductivityReport]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = (object?)userId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iRoleId", SqlDbType.Int) { Value = (object?)roleId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = (object?)isActive ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.NVarChar, 100) { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : searchText.Trim() });

            return await ReadUserProductivityRecordsAsync(cmd, ct);
        }
        catch (SqlException)
        {
            const string fallbackSql = @"
                DECLARE @TodayStart DATETIMEOFFSET = CAST(CAST(SYSDATETIMEOFFSET() AS DATE) AS DATETIMEOFFSET);
                SELECT 
                    u.iUserId AS UserId,
                    u.sUserName AS Username,
                    u.sFullName AS FullName,
                    u.sPhone AS Phone,
                    u.sWhatsappNumber AS WhatsappNumber,
                    u.sEmail AS Email,
                    u.iRoleId AS RoleId,
                    ISNULL(r.sRoleName, 'User') AS RoleName,
                    u.iDepartmentId AS DepartmentId,
                    dpt.sDepartmentName AS DepartmentName,
                    u.iZoneId AS ZoneId,
                    z.sZoneName AS ZoneName,
                    u.bIsActive AS IsActive,
                    u.bIsLocked AS IsLocked,
                    COALESCE(
                        u.dtLastLogin,
                        (SELECT MAX(lh.dtLoginAt) FROM [Adt].[LoginHistory] lh WHERE lh.iUserId = u.iUserId AND (lh.bIsSuccess = 1 OR lh.bIsSuccess IS NULL))
                    ) AS LastLoginAt,
                    ISNULL((SELECT COUNT(*) FROM [dms].[Documents] d WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate) AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))), 0) AS UploadedFilesCount,
                    ISNULL((SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) FROM [dms].[Documents] d WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate) AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))), 0) AS TotalScannedPages,
                    ISNULL((SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) FROM [dms].[Documents] d WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND d.dtCreatedDate >= @TodayStart), 0) AS PagesToday,
                    ISNULL((SELECT COUNT(*) FROM [dms].[Documents] d LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate) AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))), 0) AS ApprovedFilesCount,
                    ISNULL((SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) FROM [dms].[Documents] d LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate) AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))), 0) AS ApprovedPages,
                    ISNULL((SELECT COUNT(*) FROM [dms].[Documents] d LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate) AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))), 0) AS RejectedFilesCount,
                    ISNULL((SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) FROM [dms].[Documents] d LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate) AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))), 0) AS RejectedPages,
                    ISNULL((SELECT COUNT(*) FROM [dms].[Documents] d LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.iStatusId IN (20, 21)) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate) AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))), 0) AS PendingFilesCount,
                    ISNULL((SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) FROM [dms].[Documents] d LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId) AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.iStatusId IN (20, 21)) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@dtFromDate IS NULL OR d.dtCreatedDate >= @dtFromDate) AND (@dtToDate IS NULL OR d.dtCreatedDate < DATEADD(DAY, 1, @dtToDate))), 0) AS PendingPages,
                    ISNULL((SELECT COUNT(*) FROM [dms].[AgencyCheckerReviews] r WHERE r.iCheckerUserId = u.iUserId AND (@dtFromDate IS NULL OR r.dtReviewedAt >= @dtFromDate) AND (@dtToDate IS NULL OR r.dtReviewedAt < DATEADD(DAY, 1, @dtToDate))), 0) AS CheckerReviewedFiles,
                    ISNULL((SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) FROM [dms].[AgencyCheckerReviews] r INNER JOIN [dms].[Documents] d ON r.iDocId = d.iDocId WHERE r.iCheckerUserId = u.iUserId AND (@dtFromDate IS NULL OR r.dtReviewedAt >= @dtFromDate) AND (@dtToDate IS NULL OR r.dtReviewedAt < DATEADD(DAY, 1, @dtToDate))), 0) AS CheckerReviewedPages
                FROM [master].[User] u
                LEFT JOIN [master].[Role] r ON u.iRoleId = r.iRoleId
                LEFT JOIN [master].[Department] dpt ON u.iDepartmentId = dpt.iDepartmentId
                LEFT JOIN [master].[Zone] z ON u.iZoneId = z.iZoneId
                WHERE (@iUserId IS NULL OR u.iUserId = @iUserId)
                  AND (@iRoleId IS NULL OR u.iRoleId = @iRoleId)
                  AND (@iDepartmentId IS NULL OR u.iDepartmentId = @iDepartmentId)
                  AND (@iZoneId IS NULL OR u.iZoneId = @iZoneId)
                  AND (@bIsActive IS NULL OR u.bIsActive = @bIsActive)
                  AND (@sSearchText IS NULL 
                       OR u.sFullName LIKE '%' + @sSearchText + '%'
                       OR u.sUserName LIKE '%' + @sSearchText + '%'
                       OR u.sPhone LIKE '%' + @sSearchText + '%'
                       OR u.sEmail LIKE '%' + @sSearchText + '%')
                ORDER BY u.sFullName ASC;";

            await using var fallbackCmd = new SqlCommand(fallbackSql, (SqlConnection)connection);
            fallbackCmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@iUserId", SqlDbType.Int) { Value = (object?)userId ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@iRoleId", SqlDbType.Int) { Value = (object?)roleId ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@bIsActive", SqlDbType.Bit) { Value = (object?)isActive ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.NVarChar, 100) { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : searchText.Trim() });

            return await ReadUserProductivityRecordsAsync(fallbackCmd, ct);
        }
    }

    private static async Task<IReadOnlyList<AdminUserProductivityRecord>> ReadUserProductivityRecordsAsync(SqlCommand cmd, CancellationToken ct)
    {
        var list = new List<AdminUserProductivityRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new AdminUserProductivityRecord
            {
                UserId = reader.GetInt32(reader.GetOrdinal("UserId")),
                Username = GetNullableString(reader, "Username") ?? string.Empty,
                FullName = GetNullableString(reader, "FullName") ?? string.Empty,
                Phone = GetNullableString(reader, "Phone"),
                WhatsappNumber = GetNullableString(reader, "WhatsappNumber"),
                Email = GetNullableString(reader, "Email"),
                RoleId = reader.GetInt32(reader.GetOrdinal("RoleId")),
                RoleName = GetNullableString(reader, "RoleName") ?? "User",
                DepartmentId = GetNullableInt(reader, "DepartmentId"),
                DepartmentName = GetNullableString(reader, "DepartmentName"),
                ZoneId = GetNullableInt(reader, "ZoneId"),
                ZoneName = GetNullableString(reader, "ZoneName"),
                IsActive = GetNullableBool(reader, "IsActive", true),
                IsLocked = GetNullableBool(reader, "IsLocked", false),
                LastLoginAt = GetNullableDateTime(reader, "LastLoginAt"),
                UploadedFilesCount = reader.GetInt32(reader.GetOrdinal("UploadedFilesCount")),
                TotalScannedPages = reader.GetInt32(reader.GetOrdinal("TotalScannedPages")),
                PagesToday = reader.GetInt32(reader.GetOrdinal("PagesToday")),
                ApprovedFilesCount = reader.GetInt32(reader.GetOrdinal("ApprovedFilesCount")),
                ApprovedPages = reader.GetInt32(reader.GetOrdinal("ApprovedPages")),
                RejectedFilesCount = reader.GetInt32(reader.GetOrdinal("RejectedFilesCount")),
                RejectedPages = reader.GetInt32(reader.GetOrdinal("RejectedPages")),
                PendingFilesCount = reader.GetInt32(reader.GetOrdinal("PendingFilesCount")),
                PendingPages = reader.GetInt32(reader.GetOrdinal("PendingPages")),
                CheckerReviewedFiles = reader.GetInt32(reader.GetOrdinal("CheckerReviewedFiles")),
                CheckerReviewedPages = reader.GetInt32(reader.GetOrdinal("CheckerReviewedPages"))
            });
        }
        return list;
    }

    public async Task<IReadOnlyList<DepartmentProgressRecord>> GetDepartmentProgressReportAsync(
        DateTime? fromDate, DateTime? toDate, int? zoneId,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_Reports_GetDepartmentProgress]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });

            return await ReadDepartmentProgressRecordsAsync(cmd, ct);
        }
        catch (SqlException)
        {
            const string fallbackSql = @"
                SELECT
                    dpt.iDepartmentId AS DepartmentId,
                    dpt.sDepartmentName AS DepartmentName,
                    ISNULL(z.sZoneName, N'—') AS ZoneName,
                    COUNT(d.iDocId) AS TotalFiles,
                    ISNULL(SUM(CASE WHEN d.iDocId IS NOT NULL THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS TotalPages,
                    COUNT(CASE WHEN d.iDocId IS NOT NULL AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')) THEN 1 END) AS ApprovedFiles,
                    ISNULL(SUM(CASE WHEN d.iDocId IS NOT NULL AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS ApprovedPages,
                    COUNT(CASE WHEN d.iDocId IS NOT NULL AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')) THEN 1 END) AS RejectedFiles,
                    ISNULL(SUM(CASE WHEN d.iDocId IS NOT NULL AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS RejectedPages,
                    COUNT(CASE WHEN d.iDocId IS NOT NULL AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') OR d.iStatusId IN (16, 20, 21)) THEN 1 END) AS PendingFiles,
                    ISNULL(SUM(CASE WHEN d.iDocId IS NOT NULL AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') OR d.iStatusId IN (16, 20, 21)) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS PendingPages,
                    ISNULL((SELECT COUNT(*) FROM [master].[User] u WHERE u.iDepartmentId = dpt.iDepartmentId AND u.bIsActive = 1 AND (u.iRoleId IN (7, 4) OR u.sUserName LIKE '%maker%')), 0) AS ActiveMakers,
                    ISNULL((SELECT COUNT(*) FROM [master].[User] u WHERE u.iDepartmentId = dpt.iDepartmentId AND u.bIsActive = 1 AND (u.iRoleId IN (8, 5) OR u.sUserName LIKE '%checker%')), 0) AS ActiveCheckers,
                    CAST(CASE WHEN COUNT(d.iDocId) > 0 THEN (CAST(COUNT(CASE WHEN d.iDocId IS NOT NULL AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')) THEN 1 END) AS DECIMAL(10,2)) / COUNT(d.iDocId)) * 100.0 ELSE 0.0 END AS DECIMAL(5, 2)) AS CompletionRate
                FROM [master].[Department] dpt
                LEFT JOIN [dms].[Documents] d
                    ON d.iDepartmentId = dpt.iDepartmentId
                    AND d.bIsActive = 1
                    AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                    AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
                    AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
                    AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)
                LEFT JOIN [master].[Zone] z ON COALESCE(d.iZoneId, @iZoneId, dpt.iZoneId) = z.iZoneId
                LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
                WHERE (dpt.bIsActive = 1 OR dpt.bIsActive IS NULL)
                GROUP BY dpt.iDepartmentId, dpt.sDepartmentName, z.sZoneName
                ORDER BY TotalFiles DESC, dpt.sDepartmentName ASC, z.sZoneName ASC;";

            await using var fallbackCmd = new SqlCommand(fallbackSql, (SqlConnection)connection);
            fallbackCmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });

            return await ReadDepartmentProgressRecordsAsync(fallbackCmd, ct);
        }
    }

    private static async Task<IReadOnlyList<DepartmentProgressRecord>> ReadDepartmentProgressRecordsAsync(SqlCommand cmd, CancellationToken ct)
    {
        var list = new List<DepartmentProgressRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new DepartmentProgressRecord
            {
                DepartmentId = reader.GetInt32(reader.GetOrdinal("DepartmentId")),
                DepartmentName = GetNullableString(reader, "DepartmentName") ?? string.Empty,
                ZoneName = GetNullableString(reader, "ZoneName"),
                TotalFiles = reader.GetInt32(reader.GetOrdinal("TotalFiles")),
                TotalPages = reader.GetInt32(reader.GetOrdinal("TotalPages")),
                ApprovedFiles = reader.GetInt32(reader.GetOrdinal("ApprovedFiles")),
                ApprovedPages = reader.GetInt32(reader.GetOrdinal("ApprovedPages")),
                RejectedFiles = reader.GetInt32(reader.GetOrdinal("RejectedFiles")),
                RejectedPages = reader.GetInt32(reader.GetOrdinal("RejectedPages")),
                PendingFiles = reader.GetInt32(reader.GetOrdinal("PendingFiles")),
                PendingPages = reader.GetInt32(reader.GetOrdinal("PendingPages")),
                ActiveMakers = reader.GetInt32(reader.GetOrdinal("ActiveMakers")),
                ActiveCheckers = reader.GetInt32(reader.GetOrdinal("ActiveCheckers")),
                CompletionRate = reader.GetDecimal(reader.GetOrdinal("CompletionRate"))
            });
        }
        return list;
    }

    public async Task<IReadOnlyList<DailyIntakeVsRejectionRecord>> GetDailyIntakeVsRejectionReportAsync(
        DateTime? fromDate, DateTime? toDate, int? departmentId, int? zoneId,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_Reports_GetDailyIntakeVsRejection]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });

            return await ReadDailyIntakeVsRejectionRecordsAsync(cmd, ct);
        }
        catch (SqlException)
        {
            const string fallbackSql = @"
                IF @dtFromDate IS NULL SET @dtFromDate = DATEADD(DAY, -30, CAST(SYSDATETIMEOFFSET() AS DATE));
                IF @dtToDate IS NULL SET @dtToDate = CAST(SYSDATETIMEOFFSET() AS DATE);
                ;WITH Dates AS (
                    SELECT @dtFromDate AS [Date]
                    UNION ALL
                    SELECT DATEADD(DAY, 1, [Date]) FROM Dates WHERE [Date] < @dtToDate
                )
                SELECT
                    cal.[Date] AS [Date],
                    ISNULL(intake.IntakeFiles, 0) AS IntakeFiles,
                    ISNULL(intake.IntakePages, 0) AS IntakePages,
                    ISNULL(appr.ApprovedFiles, 0) AS ApprovedFiles,
                    ISNULL(appr.ApprovedPages, 0) AS ApprovedPages,
                    ISNULL(rej.RejectedFiles, 0) AS RejectedFiles,
                    ISNULL(rej.RejectedPages, 0) AS RejectedPages,
                    ISNULL(pend.PendingFiles, 0) AS PendingFiles,
                    ISNULL(pend.PendingPages, 0) AS PendingPages,
                    CAST(CASE WHEN ISNULL(intake.IntakeFiles, 0) > 0 THEN (CAST(ISNULL(rej.RejectedFiles, 0) AS DECIMAL(10,2)) / intake.IntakeFiles) * 100.0 ELSE 0.0 END AS DECIMAL(5, 2)) AS RejectionRate
                FROM Dates cal
                OUTER APPLY (SELECT COUNT(*) AS IntakeFiles, ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS IntakePages FROM [dms].[Documents] d WHERE CAST(d.dtCreatedDate AS DATE) = cal.[Date] AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId) AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)) intake
                OUTER APPLY (SELECT COUNT(*) AS ApprovedFiles, ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS ApprovedPages FROM [dms].[AgencyCheckerReviews] r INNER JOIN [dms].[Documents] d ON r.iDocId = d.iDocId WHERE CAST(r.dtReviewedAt AS DATE) = cal.[Date] AND r.sDecision = 'approve' AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId) AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)) appr
                OUTER APPLY (SELECT COUNT(*) AS RejectedFiles, ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS RejectedPages FROM [dms].[AgencyCheckerReviews] r INNER JOIN [dms].[Documents] d ON r.iDocId = d.iDocId WHERE CAST(r.dtReviewedAt AS DATE) = cal.[Date] AND r.sDecision = 'reject' AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId) AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)) rej
                OUTER APPLY (SELECT COUNT(*) AS PendingFiles, ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS PendingPages FROM [dms].[Documents] d LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId WHERE CAST(d.dtCreatedDate AS DATE) = cal.[Date] AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.iStatusId IN (20, 21)) AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL) AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId) AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)) pend
                ORDER BY cal.[Date] DESC
                OPTION (MAXRECURSION 1000);";

            await using var fallbackCmd = new SqlCommand(fallbackSql, (SqlConnection)connection);
            fallbackCmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
            fallbackCmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)zoneId ?? DBNull.Value });

            return await ReadDailyIntakeVsRejectionRecordsAsync(fallbackCmd, ct);
        }
    }

    private static async Task<IReadOnlyList<DailyIntakeVsRejectionRecord>> ReadDailyIntakeVsRejectionRecordsAsync(SqlCommand cmd, CancellationToken ct)
    {
        var list = new List<DailyIntakeVsRejectionRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new DailyIntakeVsRejectionRecord
            {
                Date = reader.GetDateTime(reader.GetOrdinal("Date")),
                IntakeFiles = reader.GetInt32(reader.GetOrdinal("IntakeFiles")),
                IntakePages = reader.GetInt32(reader.GetOrdinal("IntakePages")),
                ApprovedFiles = reader.GetInt32(reader.GetOrdinal("ApprovedFiles")),
                ApprovedPages = reader.GetInt32(reader.GetOrdinal("ApprovedPages")),
                RejectedFiles = reader.GetInt32(reader.GetOrdinal("RejectedFiles")),
                RejectedPages = reader.GetInt32(reader.GetOrdinal("RejectedPages")),
                PendingFiles = reader.GetInt32(reader.GetOrdinal("PendingFiles")),
                PendingPages = reader.GetInt32(reader.GetOrdinal("PendingPages")),
                RejectionRate = reader.GetDecimal(reader.GetOrdinal("RejectionRate"))
            });
        }
        return list;
    }

    public async Task<(int ZoneId, int? WardId)?> GetIndexMetadataByFileNumberAsync(
        string fileNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileNumber))
            return null;

        var cleanFileNum = fileNumber.Trim();
        if (cleanFileNum.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
            cleanFileNum.EndsWith(".tif", StringComparison.OrdinalIgnoreCase) ||
            cleanFileNum.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
            cleanFileNum.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            cleanFileNum = cleanFileNum[..^4].Trim();
        }
        else if (cleanFileNum.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ||
                 cleanFileNum.EndsWith(".tiff", StringComparison.OrdinalIgnoreCase))
        {
            cleanFileNum = cleanFileNum[..^5].Trim();
        }

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand(@"
            SELECT TOP (1)
                ISNULL([iZoneId], 0) AS [iZoneId],
                [iWardId]
            FROM [dms].[DocumentIndex] WITH (NOLOCK)
            WHERE ([sFileNumber] = @cleanFileNum OR [sFileNumber] = @rawFileNum)
              AND [bIsActive] = 1", (SqlConnection)connection);

        cmd.Parameters.Add(new SqlParameter("@cleanFileNum", SqlDbType.NVarChar, 500) { Value = cleanFileNum });
        cmd.Parameters.Add(new SqlParameter("@rawFileNum", SqlDbType.NVarChar, 500) { Value = fileNumber.Trim() });

        await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
        if (await reader.ReadAsync(ct))
        {
            var zoneId = reader.IsDBNull(0) ? 0 : reader.GetInt32(0);
            int? wardId = reader.IsDBNull(1) ? null : reader.GetInt32(1);
            return (zoneId, wardId);
        }

        return null;
    }

    public async Task<IReadOnlyList<DocumentFolderMigrationItem>> GetDocumentsForFolderMigrationAsync(
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        var results = new List<DocumentFolderMigrationItem>();

        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_get_documents_for_folder_migration]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure,
                CommandTimeout = 120
            };

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                results.Add(MapFolderMigrationItem(reader));
            }
            return results;
        }
        catch (SqlException ex) when (ex.Number == 2812) // SP not deployed yet; direct SQL fallback
        {
            const string fallbackSql = @"
                SELECT
                    d.[iDocId],
                    d.[sStorageKey],
                    d.[sFilePath],
                    ISNULL(d.[iZoneId], 0)                      AS [iZoneId],
                    d.[iWardId],
                    CAST(d.[dtCreatedDate] AS DATETIMEOFFSET)   AS [dtCreatedDate],
                    ISNULL(NULLIF(LTRIM(RTRIM(z.[sZoneName])), N''), N'Unzoned') AS [sZoneName],
                    COALESCE(
                        NULLIF(LTRIM(RTRIM(w.[sWardName])), N''),
                        CASE WHEN w.[iWardNumber] IS NOT NULL THEN N'Block_' + CAST(w.[iWardNumber] AS NVARCHAR(20)) END,
                        N'Unblocked'
                    )                                           AS [sBlockName]
                FROM [dms].[Documents] d WITH (NOLOCK)
                LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON d.[iZoneId] = z.[iZoneId]
                LEFT JOIN [master].[Ward] w WITH (NOLOCK) ON d.[iWardId] = w.[iWardId]
                WHERE (d.[bIsDeleted] = 0 OR d.[bIsDeleted] IS NULL)
                  AND d.[dFileSize] > 0
                  AND NULLIF(LTRIM(RTRIM(d.[sStorageKey])), N'') IS NOT NULL
                ORDER BY d.[iDocId];";

            await using var fbCmd = new SqlCommand(fallbackSql, (SqlConnection)connection)
            {
                CommandTimeout = 120
            };

            await using var fbReader = await fbCmd.ExecuteReaderAsync(ct);
            while (await fbReader.ReadAsync(ct))
            {
                results.Add(MapFolderMigrationItem(fbReader));
            }
            return results;
        }
    }

    public async Task<bool> UpdateStoragePathAsync(
        int documentId, string newStorageKey, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);

        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_update_document_storage_path]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = documentId });
            cmd.Parameters.Add(new SqlParameter("@sNewStorageKey", SqlDbType.NVarChar, 1000) { Value = newStorageKey });

            await cmd.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (SqlException ex) when (ex.Number == 2812) // SP not deployed yet; direct SQL fallback
        {
            await using var fbCmd = new SqlCommand(@"
                UPDATE [dms].[Documents]
                SET [sStorageKey] = @sNewStorageKey,
                    [sFilePath]   = @sNewStorageKey,
                    [dtUpdatedAt] = SYSDATETIMEOFFSET()
                WHERE [iDocId] = @iDocId
                  AND ([bIsDeleted] = 0 OR [bIsDeleted] IS NULL);", (SqlConnection)connection);

            fbCmd.Parameters.Add(new SqlParameter("@iDocId", SqlDbType.Int) { Value = documentId });
            fbCmd.Parameters.Add(new SqlParameter("@sNewStorageKey", SqlDbType.NVarChar, 1000) { Value = newStorageKey });

            var affected = await fbCmd.ExecuteNonQueryAsync(ct);
            return affected > 0;
        }
    }

    public async Task<IReadOnlyList<DocumentVersionMigrationItem>> GetDocumentVersionsForMigrationAsync(
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        var results = new List<DocumentVersionMigrationItem>();

        try
        {
            await using var cmd = new SqlCommand(@"
                IF OBJECT_ID(N'[dms].[DocumentVersions]', N'U') IS NOT NULL
                BEGIN
                    SELECT
                        v.[iVersionId],
                        v.[iDocId],
                        v.[sStorageKey],
                        CAST(v.[dtCreatedAt] AS DATETIMEOFFSET)     AS [dtCreatedAt],
                        ISNULL(NULLIF(LTRIM(RTRIM(z.[sZoneName])), N''), N'Unzoned') AS [sZoneName],
                        COALESCE(
                            NULLIF(LTRIM(RTRIM(w.[sWardName])), N''),
                            CASE WHEN w.[iWardNumber] IS NOT NULL THEN N'Block_' + CAST(w.[iWardNumber] AS NVARCHAR(20)) END,
                            N'Unblocked'
                        )                                           AS [sBlockName]
                    FROM [dms].[DocumentVersions] v WITH (NOLOCK)
                    INNER JOIN [dms].[Documents]  d WITH (NOLOCK) ON v.[iDocId]  = d.[iDocId]
                    LEFT JOIN  [master].[Zone]    z WITH (NOLOCK) ON d.[iZoneId] = z.[iZoneId]
                    LEFT JOIN  [master].[Ward]    w WITH (NOLOCK) ON d.[iWardId] = w.[iWardId]
                    WHERE NULLIF(LTRIM(RTRIM(v.[sStorageKey])), N'') IS NOT NULL
                    ORDER BY v.[iVersionId];
                END", (SqlConnection)connection)
            {
                CommandTimeout = 120
            };

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var createdAt = reader.IsDBNull(3)
                    ? DateTimeOffset.UtcNow
                    : reader.GetFieldValue<DateTimeOffset>(3);

                results.Add(new DocumentVersionMigrationItem
                {
                    VersionId = reader.GetInt32(0),
                    DocumentId = reader.GetInt32(1),
                    StorageKey = reader.GetString(2),
                    CreatedAt = createdAt,
                    ZoneName = reader.IsDBNull(4) ? "Unzoned" : reader.GetString(4),
                    BlockName = reader.IsDBNull(5) ? "Unblocked" : reader.GetString(5)
                });
            }
        }
        catch
        {
            // Non-fatal if DocumentVersions table is unavailable
        }

        return results;
    }

    public async Task<bool> UpdateVersionStoragePathAsync(
        int versionId, string newStorageKey, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);

        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_update_document_version_storage_path]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.Add(new SqlParameter("@iVersionId", SqlDbType.Int) { Value = versionId });
            cmd.Parameters.Add(new SqlParameter("@sNewStorageKey", SqlDbType.NVarChar, 1000) { Value = newStorageKey });

            await cmd.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (SqlException ex) when (ex.Number == 2812)
        {
            await using var fbCmd = new SqlCommand(@"
                IF OBJECT_ID(N'[dms].[DocumentVersions]', N'U') IS NOT NULL
                BEGIN
                    UPDATE [dms].[DocumentVersions]
                    SET [sStorageKey] = @sNewStorageKey
                    WHERE [iVersionId] = @iVersionId;
                END", (SqlConnection)connection);

            fbCmd.Parameters.Add(new SqlParameter("@iVersionId", SqlDbType.Int) { Value = versionId });
            fbCmd.Parameters.Add(new SqlParameter("@sNewStorageKey", SqlDbType.NVarChar, 1000) { Value = newStorageKey });

            await fbCmd.ExecuteNonQueryAsync(ct);
            return true;
        }
    }

    private static DocumentFolderMigrationItem MapFolderMigrationItem(DbDataReader reader)
    {
        var createdAt = reader.IsDBNull(5)
            ? DateTimeOffset.UtcNow
            : (reader.GetFieldValue<object>(5) is DateTimeOffset dto
                ? dto
                : new DateTimeOffset(Convert.ToDateTime(reader.GetValue(5)), TimeSpan.Zero));

        return new DocumentFolderMigrationItem
        {
            Id = reader.GetInt32(0),
            StorageKey = reader.GetString(1),
            FilePath = reader.IsDBNull(2) ? null : reader.GetString(2),
            ZoneId = reader.IsDBNull(3) ? 0 : reader.GetInt32(3),
            BlockId = reader.IsDBNull(4) ? null : reader.GetInt32(4),
            CreatedAt = createdAt,
            ZoneName = reader.IsDBNull(6) ? "Unzoned" : reader.GetString(6),
            BlockName = reader.IsDBNull(7) ? "Unblocked" : reader.GetString(7)
        };
    }
}
