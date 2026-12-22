using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using MC.DMS.Domain.Interfaces;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

public sealed class DocumentIndexRepository : IDocumentIndexRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public DocumentIndexRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<DocumentIndexResult> InsertAsync(CreateDocumentIndexCommand command, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);

        int newDocIndexId = 0;
        string fileNumber = command.FileNumber.Trim();
        string message = "Physical DocumentIndex record created successfully.";
        var cleanScanBy = string.IsNullOrWhiteSpace(command.ScanBy) ? null : command.ScanBy.Trim();

        // 1. Attempt 1: Call [dms].[sp_Document_Index_Insert] with full metadata parameters (V058/V060 schema)
        bool calledWithFullParams = false;
        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_Document_Index_Insert]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure,
                CommandTimeout = 180 // 3 minutes timeout for bulk operations
            };

            cmd.Parameters.Add(new SqlParameter("@sFileNumber", SqlDbType.NVarChar, 100) { Value = fileNumber });
            cmd.Parameters.Add(new SqlParameter("@sFileName", SqlDbType.NVarChar, 500) { Value = (object?)command.FileName?.Trim() ?? string.Empty });
            cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = command.DepartmentId });
            cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)command.CategoryId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iCreatedBy", SqlDbType.Int) { Value = command.CreatedBy });
            cmd.Parameters.Add(new SqlParameter("@iYear", SqlDbType.Int) { Value = (object?)command.Year ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)command.ZoneId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = (object?)command.WardId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtDocReceivedDate", SqlDbType.DateTimeOffset) { Value = (object?)command.DocReceivedDate ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtDocReturnDate", SqlDbType.DateTimeOffset) { Value = (object?)command.DocReturnDate ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@sScanBy", SqlDbType.NVarChar, 150) { Value = (object?)cleanScanBy ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtScanDate", SqlDbType.DateTimeOffset) { Value = (object?)command.ScanDate ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iSubCategoryId", SqlDbType.Int) { Value = (object?)command.SubCategoryId ?? DBNull.Value });

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                newDocIndexId = reader.GetInt32(reader.GetOrdinal("iDocIndexId"));
                fileNumber = reader.GetString(reader.GetOrdinal("sFileNumber"));
                message = reader.GetString(reader.GetOrdinal("Message"));
                calledWithFullParams = true;
            }
        }
        catch (SqlException sqlEx) when (sqlEx.Message.Contains("too many arguments") || sqlEx.Message.Contains("is not a parameter"))
        {
            // Database has older 12-parameter or 5-parameter sp_Document_Index_Insert; fall back below
            calledWithFullParams = false;
        }

        // 2. Fallback: If DB has legacy 5-param SP, insert with 5 params and update metadata directly (WITHOUT any DDL ALTER TABLE)
        if (!calledWithFullParams)
        {
            await using var legacyCmd = new SqlCommand("[dms].[sp_Document_Index_Insert]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure,
                CommandTimeout = 180
            };

            legacyCmd.Parameters.Add(new SqlParameter("@sFileNumber", SqlDbType.NVarChar, 100) { Value = fileNumber });
            legacyCmd.Parameters.Add(new SqlParameter("@sFileName", SqlDbType.NVarChar, 500) { Value = (object?)command.FileName?.Trim() ?? string.Empty });
            legacyCmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = command.DepartmentId });
            legacyCmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)command.CategoryId ?? DBNull.Value });
            legacyCmd.Parameters.Add(new SqlParameter("@iCreatedBy", SqlDbType.Int) { Value = command.CreatedBy });

            await using var reader = await legacyCmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                newDocIndexId = reader.GetInt32(reader.GetOrdinal("iDocIndexId"));
                fileNumber = reader.GetString(reader.GetOrdinal("sFileNumber"));
                message = reader.GetString(reader.GetOrdinal("Message"));
            }
            else
            {
                throw new InvalidOperationException("Failed to insert DocumentIndex record.");
            }
            await reader.CloseAsync();

            // Direct update of extra metadata on the created row by Primary Key (Fast, no DDL locks)
            if (newDocIndexId > 0 && (
                command.DocReceivedDate.HasValue ||
                command.DocReturnDate.HasValue ||
                command.ZoneId.HasValue ||
                command.WardId.HasValue ||
                command.Year.HasValue ||
                !string.IsNullOrWhiteSpace(cleanScanBy) ||
                command.ScanDate.HasValue))
            {
                try
                {
                    await using var updateCmd = new SqlCommand(@"
                        UPDATE [dms].[DocumentIndex] 
                        SET [dtDocReceivedDate] = COALESCE(@dtDocReceivedDate, [dtDocReceivedDate]),
                            [dtDocReturnDate] = COALESCE(@dtDocReturnDate, [dtDocReturnDate]),
                            [iZoneId] = COALESCE(@iZoneId, [iZoneId]),
                            [iWardId] = COALESCE(@iWardId, [iWardId]),
                            [iYear] = COALESCE(@iYear, [iYear]),
                            [sScanBy] = COALESCE(NULLIF(LTRIM(RTRIM(@sScanBy)), N''), [sScanBy]),
                            [dtScanDate] = COALESCE(@dtScanDate, [dtScanDate]),
                            [dtUpdatedDate] = SYSDATETIMEOFFSET() 
                        WHERE [iDocIndexId] = @iDocIndexId;",
                        (SqlConnection)connection)
                    {
                        CommandTimeout = 180
                    };

                    updateCmd.Parameters.Add(new SqlParameter("@dtDocReceivedDate", SqlDbType.DateTimeOffset) { Value = (object?)command.DocReceivedDate ?? DBNull.Value });
                    updateCmd.Parameters.Add(new SqlParameter("@dtDocReturnDate", SqlDbType.DateTimeOffset) { Value = (object?)command.DocReturnDate ?? DBNull.Value });
                    updateCmd.Parameters.Add(new SqlParameter("@iZoneId", SqlDbType.Int) { Value = (object?)command.ZoneId ?? DBNull.Value });
                    updateCmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = (object?)command.WardId ?? DBNull.Value });
                    updateCmd.Parameters.Add(new SqlParameter("@iYear", SqlDbType.Int) { Value = (object?)command.Year ?? DBNull.Value });
                    updateCmd.Parameters.Add(new SqlParameter("@sScanBy", SqlDbType.NVarChar, 150) { Value = (object?)cleanScanBy ?? DBNull.Value });
                    updateCmd.Parameters.Add(new SqlParameter("@dtScanDate", SqlDbType.DateTimeOffset) { Value = (object?)command.ScanDate ?? DBNull.Value });
                    updateCmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = newDocIndexId });

                    await updateCmd.ExecuteNonQueryAsync(ct);
                }
                catch
                {
                    // Ignore non-critical optional metadata update failures on legacy schemas
                }
            }
        }

        if (newDocIndexId > 0 && command.SubCategoryId is > 0)
        {
            try
            {
                await using var subCatCmd = new SqlCommand("[dms].[sp_Document_Index_SubCategory]", (SqlConnection)connection)
                {
                    CommandType = CommandType.StoredProcedure,
                    CommandTimeout = 60
                };
                subCatCmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 20) { Value = "Save" });
                subCatCmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = newDocIndexId });
                subCatCmd.Parameters.Add(new SqlParameter("@iSubCategoryId", SqlDbType.Int) { Value = command.SubCategoryId.Value });
                await subCatCmd.ExecuteNonQueryAsync(ct);
            }
            catch
            {
                // Ignore if stored procedure has not been deployed yet
            }
        }

        return new DocumentIndexResult(newDocIndexId, fileNumber, message);
    }

    private static string? NormalizeWardDisplay(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        return Regex.Replace(
            value,
            @"\bward\b",
            match => char.IsUpper(match.Value[0]) ? "Block" : "block",
            RegexOptions.IgnoreCase);
    }

    public async Task<(IReadOnlyList<DocumentIndexRecord> Records, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        string? searchText = null,
        int? departmentId = null,
        int? categoryId = null,
        int? year = null,
        bool? pendingUploadOnly = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int? createdBy = null,
        int? wardId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);

        var list = new List<DocumentIndexRecord>();
        var totalCount = 0;
        var hasDocOrd = -1;
        bool hasScanCols = false;
        int effectivePageSize = Math.Clamp(pageSize, 1, 10000);

        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_GetSupervisorList]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };

            cmd.Parameters.Add(new SqlParameter("@sSearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)searchText?.Trim() ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.DateTime2) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.DateTime2) { Value = (object?)toDate?.Date.AddDays(1).AddTicks(-1) ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@iPageNumber", SqlDbType.Int) { Value = Math.Max(1, page) });
            cmd.Parameters.Add(new SqlParameter("@iPageSize", SqlDbType.Int) { Value = effectivePageSize });
            if (pendingUploadOnly.HasValue)
            {
                cmd.Parameters.Add(new SqlParameter("@bPendingUploadOnly", SqlDbType.Bit) { Value = pendingUploadOnly.Value });
            }
            if (createdBy.HasValue)
            {
                cmd.Parameters.Add(new SqlParameter("@iCreatedBy", SqlDbType.Int) { Value = createdBy.Value });
            }
            if (wardId.HasValue)
            {
                cmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = wardId.Value });
            }

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                if (totalCount == 0)
                {
                    int totalCountOrdinal = -1;
                    try { totalCountOrdinal = reader.GetOrdinal("TotalCount"); } catch { }
                    if (totalCountOrdinal >= 0 && !reader.IsDBNull(totalCountOrdinal))
                    {
                        totalCount = Convert.ToInt32(reader.GetValue(totalCountOrdinal));
                    }
                }

                int docIndexId = reader.GetInt32(reader.GetOrdinal("iDocIndexId"));
                string fileNumber = reader.GetString(reader.GetOrdinal("sFileNumber"));
                string fileName = reader.GetString(reader.GetOrdinal("sFileName"));
                int fileYear = reader.GetInt32(reader.GetOrdinal("iYear"));
                
                DateTimeOffset docReceivedDate = DateTimeOffset.MinValue;
                int rcvOrd = reader.GetOrdinal("dtDocReceivedDate");
                if (!reader.IsDBNull(rcvOrd))
                {
                    var val = reader.GetValue(rcvOrd);
                    docReceivedDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
                }

                DateTimeOffset? docReturnDate = null;
                int retOrd = reader.GetOrdinal("dtDocReturnDate");
                if (!reader.IsDBNull(retOrd))
                {
                    var val = reader.GetValue(retOrd);
                    docReturnDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
                }

                int deptId = reader.GetInt32(reader.GetOrdinal("iDepartmentId"));
                string? deptName = reader.IsDBNull(reader.GetOrdinal("sDepartmentName")) ? null : reader.GetString(reader.GetOrdinal("sDepartmentName"));

                int? catId = reader.IsDBNull(reader.GetOrdinal("iCategoryId")) ? null : reader.GetInt32(reader.GetOrdinal("iCategoryId"));
                string? catName = reader.IsDBNull(reader.GetOrdinal("sCategoryName")) ? null : reader.GetString(reader.GetOrdinal("sCategoryName"));

                bool isActive = reader.GetBoolean(reader.GetOrdinal("bIsActive"));
                int recordCreatedBy = reader.GetInt32(reader.GetOrdinal("iCreatedBy"));

                DateTimeOffset createdDate = DateTimeOffset.MinValue;
                int cdOrd = reader.GetOrdinal("dtCreatedDate");
                if (!reader.IsDBNull(cdOrd))
                {
                    var val = reader.GetValue(cdOrd);
                    createdDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
                }

                string? createdByName = null;
                int nameOrd = -1;
                try { nameOrd = reader.GetOrdinal("sCreatedByName"); } catch { }
                if (nameOrd < 0) { try { nameOrd = reader.GetOrdinal("sFullName"); } catch { } }
                if (nameOrd < 0) { try { nameOrd = reader.GetOrdinal("CreatedByName"); } catch { } }
                if (nameOrd >= 0 && !reader.IsDBNull(nameOrd))
                {
                    createdByName = reader.GetString(nameOrd);
                }

                bool hasDocument = false;
                try { hasDocOrd = reader.GetOrdinal("bHasDocument"); } catch { }
                if (hasDocOrd >= 0 && !reader.IsDBNull(hasDocOrd))
                {
                    var val = reader.GetValue(hasDocOrd);
                    hasDocument = val is bool b ? b : Convert.ToInt32(val) == 1;
                }

                int? zoneId = null;
                int zOrd = -1;
                try { zOrd = reader.GetOrdinal("iZoneId"); } catch { }
                if (zOrd >= 0 && !reader.IsDBNull(zOrd)) zoneId = reader.GetInt32(zOrd);

                string? zoneName = null;
                int znOrd = -1;
                try { znOrd = reader.GetOrdinal("sZoneName"); } catch { }
                if (znOrd >= 0 && !reader.IsDBNull(znOrd)) zoneName = reader.GetString(znOrd);

                int? recWardId = null;
                int wOrd = -1;
                try { wOrd = reader.GetOrdinal("iWardId"); } catch { }
                if (wOrd >= 0 && !reader.IsDBNull(wOrd)) recWardId = reader.GetInt32(wOrd);

                string? wardName = null;
                int wnOrd = -1;
                try { wnOrd = reader.GetOrdinal("sWardName"); } catch { }
                if (wnOrd >= 0 && !reader.IsDBNull(wnOrd)) wardName = NormalizeWardDisplay(reader.GetString(wnOrd));

                string? scanBy = null;
                int scanByOrd = -1;
                try { scanByOrd = reader.GetOrdinal("sScanBy"); } catch { }
                if (scanByOrd >= 0)
                {
                    hasScanCols = true;
                    if (!reader.IsDBNull(scanByOrd)) scanBy = reader.GetString(scanByOrd);
                }

                DateTimeOffset? scanDate = null;
                int scanDateOrd = -1;
                try { scanDateOrd = reader.GetOrdinal("dtScanDate"); } catch { }
                if (scanDateOrd >= 0)
                {
                    hasScanCols = hasScanCols && true;
                    if (!reader.IsDBNull(scanDateOrd))
                    {
                        var val = reader.GetValue(scanDateOrd);
                        scanDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
                    }
                }
                else
                {
                    hasScanCols = false;
                }

                var record = new DocumentIndexRecord(
                    DocIndexId: docIndexId,
                    FileNumber: fileNumber,
                    FileName: fileName,
                    Year: fileYear,
                    DocReceivedDate: docReceivedDate,
                    DocReturnDate: docReturnDate,
                    DepartmentId: deptId,
                    DepartmentName: deptName,
                    CategoryId: catId,
                    CategoryName: catName,
                    IsActive: isActive,
                    CreatedBy: recordCreatedBy,
                    CreatedByName: createdByName,
                    CreatedDate: createdDate,
                    UpdatedDate: createdDate,
                    TotalCount: totalCount,
                    HasDocument: hasDocument,
                    ZoneId: zoneId,
                    ZoneName: zoneName,
                    WardId: recWardId,
                    WardName: wardName,
                    ScanBy: scanBy,
                    ScanDate: scanDate
                );

                list.Add(record);
            }
        }
        catch (SqlException ex) when (ex.Number == 8144) // Procedure parameter mismatch fallback
        {
            var offset = (Math.Max(1, page) - 1) * effectivePageSize;
            await using var fbCmd = new SqlCommand(@"
                SELECT
                    COUNT(1) OVER() AS TotalCount,
                    idx.[iDocIndexId],
                    idx.[sFileNumber],
                    idx.[sFileName],
                    idx.[iYear],
                    idx.[dtCreatedDate],
                    idx.[iDepartmentId],
                    d.[sDepartmentName],
                    idx.[iCategoryId],
                    c.[sCategoryName],
                    idx.[iZoneId],
                    z.[sZoneName],
                    idx.[iWardId],
                    w.[sWardName],
                    idx.[dtDocReceivedDate],
                    idx.[dtDocReturnDate],
                    idx.[iCreatedBy],
                    u.[sFullName] AS sCreatedByName,
                    idx.[bIsActive],
                    CASE WHEN EXISTS (
                        SELECT 1 FROM [dms].[Documents] doc
                        WHERE (doc.[iDocIndexId] = idx.[iDocIndexId] OR doc.[sFileNumber] = idx.[sFileNumber])
                          AND doc.[bIsDeleted] = 0
                          AND doc.[dFileSize] > 0
                    ) THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS bHasDocument
                FROM [dms].[DocumentIndex] idx
                LEFT JOIN [master].[Department] d ON idx.[iDepartmentId] = d.[iDepartmentId]
                LEFT JOIN [master].[Category] c ON idx.[iCategoryId] = c.[iCategoryId]
                LEFT JOIN [master].[Zone] z ON idx.[iZoneId] = z.[iZoneId]
                LEFT JOIN [master].[Ward] w ON idx.[iWardId] = w.[iWardId]
                LEFT JOIN [master].[User] u ON idx.[iCreatedBy] = u.[iUserId]
                WHERE idx.[bIsActive] = 1
                  AND (
                        @sSearchTerm IS NULL
                        OR LTRIM(RTRIM(@sSearchTerm)) = ''
                        OR idx.[sFileNumber] LIKE '%' + @sSearchTerm + '%'
                        OR idx.[sFileName] LIKE '%' + @sSearchTerm + '%'
                      )
                  AND (@iDepartmentId IS NULL OR idx.[iDepartmentId] = @iDepartmentId)
                  AND (@iCategoryId IS NULL OR idx.[iCategoryId] = @iCategoryId)
                  AND (@iWardId IS NULL OR idx.[iWardId] = @iWardId)
                  AND (@dtFromDate IS NULL OR ISNULL(idx.[dtDocReceivedDate], idx.[dtCreatedDate]) >= @dtFromDate)
                  AND (@dtToDate IS NULL OR ISNULL(idx.[dtDocReceivedDate], idx.[dtCreatedDate]) <= @dtToDate)
                  AND (@iCreatedBy IS NULL OR idx.[iCreatedBy] = @iCreatedBy)
                  AND (
                        @bPendingUploadOnly IS NULL OR @bPendingUploadOnly = 0
                        OR NOT EXISTS (
                            SELECT 1 FROM [dms].[Documents] doc
                            WHERE (doc.[iDocIndexId] = idx.[iDocIndexId] OR doc.[sFileNumber] = idx.[sFileNumber])
                              AND doc.[bIsDeleted] = 0
                              AND doc.[dFileSize] > 0
                        )
                      )
                ORDER BY idx.[dtCreatedDate] DESC
                OFFSET @iOffset ROWS
                FETCH NEXT @iPageSize ROWS ONLY;", (SqlConnection)connection);

            fbCmd.Parameters.Add(new SqlParameter("@sSearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)searchText?.Trim() ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = (object?)wardId ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.DateTime2) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.DateTime2) { Value = (object?)toDate?.Date.AddDays(1).AddTicks(-1) ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@iCreatedBy", SqlDbType.Int) { Value = (object?)createdBy ?? DBNull.Value });
            fbCmd.Parameters.Add(new SqlParameter("@iOffset", SqlDbType.Int) { Value = offset });
            fbCmd.Parameters.Add(new SqlParameter("@iPageSize", SqlDbType.Int) { Value = effectivePageSize });
            fbCmd.Parameters.Add(new SqlParameter("@bPendingUploadOnly", SqlDbType.Bit) { Value = (object?)pendingUploadOnly ?? DBNull.Value });

            list.Clear();
            totalCount = 0;
            hasDocOrd = 19;
            hasScanCols = false;

            await using var fbReader = await fbCmd.ExecuteReaderAsync(ct);
            while (await fbReader.ReadAsync(ct))
            {
                if (totalCount == 0)
                {
                    totalCount = Convert.ToInt32(fbReader.GetValue(0));
                }

                int docIndexId = fbReader.GetInt32(1);
                string fileNumber = fbReader.GetString(2);
                string fileName = fbReader.GetString(3);
                int fileYear = fbReader.GetInt32(4);

                DateTimeOffset createdDate = DateTimeOffset.MinValue;
                if (!fbReader.IsDBNull(5))
                {
                    var val = fbReader.GetValue(5);
                    createdDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
                }

                int deptId = fbReader.GetInt32(6);
                string? deptName = fbReader.IsDBNull(7) ? null : fbReader.GetString(7);
                int? catId = fbReader.IsDBNull(8) ? null : fbReader.GetInt32(8);
                string? catName = fbReader.IsDBNull(9) ? null : fbReader.GetString(9);
                int? fbZoneId = fbReader.IsDBNull(10) ? null : fbReader.GetInt32(10);
                string? fbZoneName = fbReader.IsDBNull(11) ? null : fbReader.GetString(11);
                int? fbWardId = fbReader.IsDBNull(12) ? null : fbReader.GetInt32(12);
                string? fbWardName = fbReader.IsDBNull(13) ? null : NormalizeWardDisplay(fbReader.GetString(13));

                DateTimeOffset docReceivedDate = DateTimeOffset.MinValue;
                if (!fbReader.IsDBNull(14))
                {
                    var val = fbReader.GetValue(14);
                    docReceivedDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
                }

                DateTimeOffset? docReturnDate = null;
                if (!fbReader.IsDBNull(15))
                {
                    var val = fbReader.GetValue(15);
                    docReturnDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
                }

                int recordCreatedBy = fbReader.GetInt32(16);
                string? createdByName = fbReader.IsDBNull(17) ? null : fbReader.GetString(17);
                bool isActive = fbReader.GetBoolean(18);
                bool hasDocument = !fbReader.IsDBNull(19) && fbReader.GetBoolean(19);

                list.Add(new DocumentIndexRecord(
                    DocIndexId: docIndexId,
                    FileNumber: fileNumber,
                    FileName: fileName,
                    Year: fileYear,
                    DocReceivedDate: docReceivedDate,
                    DocReturnDate: docReturnDate,
                    DepartmentId: deptId,
                    DepartmentName: deptName,
                    CategoryId: catId,
                    CategoryName: catName,
                    IsActive: isActive,
                    CreatedBy: recordCreatedBy,
                    CreatedByName: createdByName,
                    CreatedDate: createdDate,
                    UpdatedDate: createdDate,
                    TotalCount: totalCount,
                    HasDocument: hasDocument,
                    ZoneId: fbZoneId,
                    ZoneName: fbZoneName,
                    WardId: fbWardId,
                    WardName: fbWardName
                ));
            }
        }

        // Hydrate sScanBy / dtScanDate if SP or fallback did not select them yet
        if (list.Count > 0 && !hasScanCols)
        {
            try
            {
                var inIds = string.Join(",", list.Select(r => r.DocIndexId));
                await using var scanCmd = new SqlCommand($@"
                    SELECT iDocIndexId, sScanBy, dtScanDate
                    FROM [dms].[DocumentIndex]
                    WHERE iDocIndexId IN ({inIds})", (SqlConnection)connection);

                var scanInfo = new Dictionary<int, (string? ScanBy, DateTimeOffset? ScanDate)>();
                await using var scanReader = await scanCmd.ExecuteReaderAsync(ct);
                while (await scanReader.ReadAsync(ct))
                {
                    var id = scanReader.GetInt32(0);
                    var sBy = scanReader.IsDBNull(1) ? null : scanReader.GetString(1);
                    DateTimeOffset? sDate = null;
                    if (!scanReader.IsDBNull(2))
                    {
                        var val = scanReader.GetValue(2);
                        sDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
                    }
                    scanInfo[id] = (sBy, sDate);
                }

                if (scanInfo.Count > 0)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (scanInfo.TryGetValue(list[i].DocIndexId, out var info))
                        {
                            list[i] = list[i] with { ScanBy = info.ScanBy, ScanDate = info.ScanDate };
                        }
                    }
                }
            }
            catch { }
        }

        // Hydrate SubCategoryId / SubCategoryName via stored procedure
        if (list.Count > 0)
        {
            try
            {
                var docIdsCsv = string.Join(",", list.Select(r => r.DocIndexId));
                await using var subCatCmd = new SqlCommand("[dms].[sp_Document_Index_SubCategory]", (SqlConnection)connection)
                {
                    CommandType = CommandType.StoredProcedure,
                    CommandTimeout = 60
                };
                subCatCmd.Parameters.Add(new SqlParameter("@sAction", SqlDbType.VarChar, 20) { Value = "GetByIds" });
                subCatCmd.Parameters.Add(new SqlParameter("@sDocIndexIds", SqlDbType.NVarChar, -1) { Value = docIdsCsv });

                var subCatInfo = new Dictionary<int, (int? SubCategoryId, string? SubCategoryName)>();
                await using var subCatReader = await subCatCmd.ExecuteReaderAsync(ct);
                while (await subCatReader.ReadAsync(ct))
                {
                    var id = subCatReader.GetInt32(0);
                    int? scId = subCatReader.IsDBNull(1) ? null : subCatReader.GetInt32(1);
                    string? scName = subCatReader.IsDBNull(2) ? null : subCatReader.GetString(2);
                    subCatInfo[id] = (scId, scName);
                }

                if (subCatInfo.Count > 0)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (subCatInfo.TryGetValue(list[i].DocIndexId, out var sc))
                        {
                            list[i] = list[i] with { SubCategoryId = sc.SubCategoryId, SubCategoryName = sc.SubCategoryName };
                        }
                    }
                }
            }
            catch { }
        }

        // Check documents table if stored procedure did not return bHasDocument
        if (list.Count > 0 && hasDocOrd < 0)
        {
            try
            {
                var inIds = string.Join(",", list.Select(r => r.DocIndexId));
                var fileEscaped = string.Join(",", list.Select(r => $"'{r.FileNumber.Replace("'", "''")}'"));
                await using var docCheckCmd = new SqlCommand($@"
                    SELECT DISTINCT iDocIndexId, sFileNumber 
                    FROM [dms].[Documents] 
                    WHERE ((iDocIndexId IS NOT NULL AND iDocIndexId IN ({inIds})) OR sFileNumber IN ({fileEscaped}))
                      AND bIsDeleted = 0 
                      AND dFileSize > 0", (SqlConnection)connection);

                var uploadedIndexIds = new HashSet<int>();
                var uploadedFileNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                await using var docReader = await docCheckCmd.ExecuteReaderAsync(ct);
                while (await docReader.ReadAsync(ct))
                {
                    if (!docReader.IsDBNull(0)) uploadedIndexIds.Add(docReader.GetInt32(0));
                    if (!docReader.IsDBNull(1)) uploadedFileNumbers.Add(docReader.GetString(1));
                }

                for (int i = 0; i < list.Count; i++)
                {
                    bool hasDoc = uploadedIndexIds.Contains(list[i].DocIndexId) || uploadedFileNumbers.Contains(list[i].FileNumber);
                    list[i] = list[i] with { HasDocument = hasDoc };
                }

                if (pendingUploadOnly == true)
                {
                    list = list.Where(r => !r.HasDocument).ToList();
                }
            }
            catch { }
        }

        // Batch resolve missing supervisor names if not returned by stored procedure
        if (list.Any(r => string.IsNullOrWhiteSpace(r.CreatedByName) && r.CreatedBy > 0))
        {
            var userIds = list.Where(r => string.IsNullOrWhiteSpace(r.CreatedByName) && r.CreatedBy > 0)
                              .Select(r => r.CreatedBy)
                              .Distinct()
                              .ToList();

            if (userIds.Count > 0)
            {
                var userNames = new Dictionary<int, string>();
                var inClause = string.Join(",", userIds);
                await using var userCmd = new SqlCommand(
                    $"SELECT iUserId, COALESCE(NULLIF(LTRIM(RTRIM(sFullName)), ''), NULLIF(LTRIM(RTRIM(sUserName)), ''), 'Supervisor') FROM [master].[User] WHERE iUserId IN ({inClause})",
                    (SqlConnection)connection);
                await using var userReader = await userCmd.ExecuteReaderAsync(ct);
                while (await userReader.ReadAsync(ct))
                {
                    var uId = userReader.GetInt32(0);
                    var uName = userReader.IsDBNull(1) ? null : userReader.GetString(1);
                    if (!string.IsNullOrWhiteSpace(uName))
                    {
                        userNames[uId] = uName;
                    }
                }

                if (userNames.Count > 0)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (string.IsNullOrWhiteSpace(list[i].CreatedByName) && userNames.TryGetValue(list[i].CreatedBy, out var resolvedName))
                        {
                            list[i] = list[i] with { CreatedByName = resolvedName };
                        }
                    }
                }
            }
        }

        // Fallback count query if SP did not provide TotalCount window function
        if (totalCount == 0 && list.Count > 0)
        {
            await using var countCmd = new SqlCommand(@"
                SELECT COUNT(1) 
                FROM [dms].[DocumentIndex] idx
                WHERE idx.[bIsActive] = 1
                  AND (@sSearchTerm IS NULL OR @sSearchTerm = '' OR idx.[sFileNumber] LIKE '%' + @sSearchTerm + '%' OR idx.[sFileName] LIKE '%' + @sSearchTerm + '%')
                  AND (@iDepartmentId IS NULL OR idx.[iDepartmentId] = @iDepartmentId)
                  AND (@iCategoryId IS NULL OR idx.[iCategoryId] = @iCategoryId)
                  AND (@iWardId IS NULL OR idx.[iWardId] = @iWardId)
                  AND (@dtFromDate IS NULL OR ISNULL(idx.[dtDocReceivedDate], idx.[dtCreatedDate]) >= @dtFromDate)
                  AND (@dtToDate IS NULL OR ISNULL(idx.[dtDocReceivedDate], idx.[dtCreatedDate]) <= @dtToDate)
                  AND (@iCreatedBy IS NULL OR idx.[iCreatedBy] = @iCreatedBy)", (SqlConnection)connection);

            countCmd.Parameters.Add(new SqlParameter("@sSearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)searchText?.Trim() ?? DBNull.Value });
            countCmd.Parameters.Add(new SqlParameter("@iDepartmentId", SqlDbType.Int) { Value = (object?)departmentId ?? DBNull.Value });
            countCmd.Parameters.Add(new SqlParameter("@iCategoryId", SqlDbType.Int) { Value = (object?)categoryId ?? DBNull.Value });
            countCmd.Parameters.Add(new SqlParameter("@iWardId", SqlDbType.Int) { Value = (object?)wardId ?? DBNull.Value });
            countCmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.DateTime2) { Value = (object?)fromDate?.Date ?? DBNull.Value });
            countCmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.DateTime2) { Value = (object?)toDate?.Date.AddDays(1).AddTicks(-1) ?? DBNull.Value });
            countCmd.Parameters.Add(new SqlParameter("@iCreatedBy", SqlDbType.Int) { Value = (object?)createdBy ?? DBNull.Value });

            var scalarCount = await countCmd.ExecuteScalarAsync(ct);
            if (scalarCount != null && scalarCount != DBNull.Value)
            {
                totalCount = Convert.ToInt32(scalarCount);
            }
            else
            {
                totalCount = list.Count;
            }
        }

        if (totalCount == 0) totalCount = list.Count;

        return (list, totalCount);
    }

    public async Task<DocumentIndexKpiResult> GetKpisAsync(int? userId = null, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_GetSupervisorDashboardCounts]", (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.Add(new SqlParameter("@iId", SqlDbType.Int) { Value = (object?)userId ?? DBNull.Value });

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            int totalIndexes = reader.IsDBNull(reader.GetOrdinal("TotalIndexes")) ? 0 : Convert.ToInt32(reader["TotalIndexes"]);
            int todayIndexes = reader.IsDBNull(reader.GetOrdinal("TodayIndexes")) ? 0 : Convert.ToInt32(reader["TodayIndexes"]);
            int returnedCount = reader.IsDBNull(reader.GetOrdinal("ReturnedCount")) ? 0 : Convert.ToInt32(reader["ReturnedCount"]);
            int pendingReturnCount = reader.IsDBNull(reader.GetOrdinal("PendingReturnCount")) ? 0 : Convert.ToInt32(reader["PendingReturnCount"]);

            int myTotalIndexes = 0;
            int myTodayIndexes = 0;
            int myReturnedCount = 0;
            int myPendingReturnCount = 0;

            try
            {
                int myTotalOrd = reader.GetOrdinal("MyTotalIndexes");
                if (myTotalOrd >= 0 && !reader.IsDBNull(myTotalOrd)) myTotalIndexes = Convert.ToInt32(reader.GetValue(myTotalOrd));
            }
            catch { }

            try
            {
                int myTodayOrd = reader.GetOrdinal("MyTodayIndexes");
                if (myTodayOrd >= 0 && !reader.IsDBNull(myTodayOrd)) myTodayIndexes = Convert.ToInt32(reader.GetValue(myTodayOrd));
            }
            catch { }

            try
            {
                int myRetOrd = reader.GetOrdinal("MyReturnedCount");
                if (myRetOrd >= 0 && !reader.IsDBNull(myRetOrd)) myReturnedCount = Convert.ToInt32(reader.GetValue(myRetOrd));
            }
            catch { }

            try
            {
                int myPendOrd = reader.GetOrdinal("MyPendingReturnCount");
                if (myPendOrd >= 0 && !reader.IsDBNull(myPendOrd)) myPendingReturnCount = Convert.ToInt32(reader.GetValue(myPendOrd));
            }
            catch { }

            // If SP has not been updated yet and userId is supplied, default personal counts
            if (myTotalIndexes == 0 && userId.HasValue && totalIndexes > 0)
            {
                myTotalIndexes = totalIndexes;
                myTodayIndexes = todayIndexes;
                myReturnedCount = returnedCount;
                myPendingReturnCount = pendingReturnCount;
            }

            return new DocumentIndexKpiResult(
                totalIndexes,
                todayIndexes,
                returnedCount,
                pendingReturnCount,
                myTotalIndexes,
                myTodayIndexes,
                myReturnedCount,
                myPendingReturnCount
            );
        }

        return new DocumentIndexKpiResult(0, 0, 0, 0, 0, 0, 0, 0);
    }

    public async Task<bool> UpdateReturnDateAsync(int docIndexId, DateTimeOffset returnDate, int updatedBy, bool isSuperAdmin = false, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);

        // Enforce ownership and finalization rules
        await using var checkCmd = new SqlCommand(
            "SELECT iCreatedBy, dtDocReturnDate FROM [dms].[DocumentIndex] WHERE [iDocIndexId] = @id AND [bIsActive] = 1",
            (SqlConnection)connection);
        checkCmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = docIndexId });

        await using var checkReader = await checkCmd.ExecuteReaderAsync(ct);
        if (!await checkReader.ReadAsync(ct))
        {
            return false;
        }

        int createdBy = checkReader.GetInt32(0);
        DateTimeOffset? existingReturnVal = null;
        if (!checkReader.IsDBNull(1))
        {
            var val = checkReader.GetValue(1);
            existingReturnVal = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
        }
        await checkReader.CloseAsync();

        if (existingReturnVal != null)
        {
            throw new InvalidOperationException("Return date has already been recorded and cannot be changed.");
        }

        // Strict ownership check: Only the supervisor who received/indexed the document (or SuperAdmin) can record its return
        if (!isSuperAdmin && createdBy != updatedBy)
        {
            throw new InvalidOperationException("You cannot return a document that was not indexed by you.");
        }

        await using var cmd = new SqlCommand("[dms].[sp_DocumentIndex_UpdateReturnDate]", (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = docIndexId });
        cmd.Parameters.Add(new SqlParameter("@dtDocReturnDate", SqlDbType.DateTimeOffset) { Value = returnDate });
        cmd.Parameters.Add(new SqlParameter("@iUpdatedBy", SqlDbType.Int) { Value = updatedBy });
        cmd.Parameters.Add(new SqlParameter("@bIsSuperAdmin", SqlDbType.Bit) { Value = isSuperAdmin });

        try
        {
            var result = await cmd.ExecuteScalarAsync(ct);
            var rowsAffected = result is int r ? r : Convert.ToInt32(result);
            return rowsAffected > 0;
        }
        catch (SqlException ex) when (ex.Number == 8144) // Procedure does not have @bIsSuperAdmin parameter yet
        {
            await using var fallbackCmd = new SqlCommand(@"
                UPDATE [dms].[DocumentIndex]
                SET [dtDocReturnDate] = @dtDocReturnDate, [iUpdatedBy] = @iUpdatedBy, [dtUpdatedDate] = SYSDATETIMEOFFSET()
                WHERE [iDocIndexId] = @iDocIndexId AND [bIsActive] = 1 AND (@bIsSuperAdmin = 1 OR [iCreatedBy] = @iUpdatedBy)", (SqlConnection)connection);
            fallbackCmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = docIndexId });
            fallbackCmd.Parameters.Add(new SqlParameter("@dtDocReturnDate", SqlDbType.DateTimeOffset) { Value = returnDate });
            fallbackCmd.Parameters.Add(new SqlParameter("@iUpdatedBy", SqlDbType.Int) { Value = updatedBy });
            fallbackCmd.Parameters.Add(new SqlParameter("@bIsSuperAdmin", SqlDbType.Bit) { Value = isSuperAdmin });

            var rowsAffected = await fallbackCmd.ExecuteNonQueryAsync(ct);
            return rowsAffected > 0;
        }
    }

    public async Task<IReadOnlyList<DocumentIndexSuggestionRecord>> GetSuggestionsAsync(string? query, int top = 10, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("[dms].[sp_DocumentIndex_GetSuggestions]", (SqlConnection)connection)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.Add(new SqlParameter("@sSearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)query?.Trim() ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iTop", SqlDbType.Int) { Value = Math.Clamp(top, 1, 50) });

        var list = new List<DocumentIndexSuggestionRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            int docIndexId = reader.GetInt32(reader.GetOrdinal("iDocIndexId"));
            string fileNumber = reader.GetString(reader.GetOrdinal("sFileNumber"));
            string fileName = reader.GetString(reader.GetOrdinal("sFileName"));
            int year = reader.GetInt32(reader.GetOrdinal("iYear"));
            int deptId = reader.GetInt32(reader.GetOrdinal("iDepartmentId"));
            string? deptName = reader.IsDBNull(reader.GetOrdinal("sDepartmentName")) ? null : reader.GetString(reader.GetOrdinal("sDepartmentName"));
            int? catId = reader.IsDBNull(reader.GetOrdinal("iCategoryId")) ? null : reader.GetInt32(reader.GetOrdinal("iCategoryId"));
            string? catName = reader.IsDBNull(reader.GetOrdinal("sCategoryName")) ? null : reader.GetString(reader.GetOrdinal("sCategoryName"));

            DateTimeOffset receivedDate = DateTimeOffset.MinValue;
            int rcvOrd = reader.GetOrdinal("dtDocReceivedDate");
            if (!reader.IsDBNull(rcvOrd))
            {
                var val = reader.GetValue(rcvOrd);
                receivedDate = val is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero) : (DateTimeOffset)val;
            }

            list.Add(new DocumentIndexSuggestionRecord(
                DocIndexId: docIndexId,
                FileNumber: fileNumber,
                FileName: fileName,
                Year: year,
                DepartmentId: deptId,
                DepartmentName: deptName,
                CategoryId: catId,
                CategoryName: catName,
                DocReceivedDate: receivedDate
            ));
        }

        return list;
    }

    public async Task<(bool Success, string Message)> DeleteAsync(int docIndexId, int deletedBy, bool isSuperAdmin = false, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);

        // Try calling the stored procedure [dms].[sp_DocumentIndex_Delete] first
        try
        {
            await using var spCmd = new SqlCommand("[dms].[sp_DocumentIndex_Delete]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };

            spCmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = docIndexId });
            spCmd.Parameters.Add(new SqlParameter("@iDeletedBy", SqlDbType.Int) { Value = deletedBy });
            spCmd.Parameters.Add(new SqlParameter("@bIsSuperAdmin", SqlDbType.Bit) { Value = isSuperAdmin });

            await using var spReader = await spCmd.ExecuteReaderAsync(ct);
            if (await spReader.ReadAsync(ct))
            {
                bool success = Convert.ToBoolean(spReader.GetValue(spReader.GetOrdinal("Success")));
                string msg = spReader.GetString(spReader.GetOrdinal("Message"));
                return (success, msg);
            }
        }
        catch (SqlException ex) when (ex.Number == 2812 || ex.Number == 8144)
        {
            // Fallback to inline parameterized SQL if procedure is not yet created in the database
        }

        // Fallback: Inline execution with safety checks
        // 1. Verify existence, status, and ownership of the DocumentIndex entry
        await using var checkCmd = new SqlCommand(@"
            SELECT [iDocIndexId], [sFileNumber], [iCreatedBy], [bIsActive]
            FROM [dms].[DocumentIndex]
            WHERE [iDocIndexId] = @iDocIndexId", (SqlConnection)connection);
        checkCmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = docIndexId });

        int createdBy = 0;
        string fileNumber = string.Empty;
        bool isActive = false;

        await using (var reader = await checkCmd.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct))
            {
                return (false, $"Document index with ID {docIndexId} was not found.");
            }
            fileNumber = reader.GetString(reader.GetOrdinal("sFileNumber"));
            createdBy = reader.GetInt32(reader.GetOrdinal("iCreatedBy"));
            isActive = reader.GetBoolean(reader.GetOrdinal("bIsActive"));
        }

        if (!isActive)
        {
            return (false, "This document index has already been deleted.");
        }

        if (!isSuperAdmin && createdBy != deletedBy && createdBy != 0)
        {
            return (false, "You cannot delete a document index that was not created by you.");
        }

        // 2. Prevent deletion if any active digitized document file is attached
        await using var docCheckCmd = new SqlCommand(@"
            SELECT COUNT(1)
            FROM [dms].[Documents]
            WHERE ([iDocIndexId] = @iDocIndexId OR [sFileNumber] = @sFileNumber)
              AND [bIsDeleted] = 0
              AND [dFileSize] > 0", (SqlConnection)connection);
        docCheckCmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = docIndexId });
        docCheckCmd.Parameters.Add(new SqlParameter("@sFileNumber", SqlDbType.NVarChar, 100) { Value = fileNumber });

        var docCount = Convert.ToInt32(await docCheckCmd.ExecuteScalarAsync(ct));
        if (docCount > 0)
        {
            return (false, "Cannot delete index because an uploaded document file is already attached to this index. Please remove the document first.");
        }

        // 3. Clean Delete: Remove empty document shell and delete DocumentIndex record
        await using var cleanDocCmd = new SqlCommand(@"
            DELETE FROM [dms].[Documents]
            WHERE ([iDocIndexId] = @iDocIndexId OR [sFileNumber] = @sFileNumber)
              AND ([dFileSize] IS NULL OR [dFileSize] = 0);", (SqlConnection)connection);
        cleanDocCmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = docIndexId });
        cleanDocCmd.Parameters.Add(new SqlParameter("@sFileNumber", SqlDbType.NVarChar, 100) { Value = fileNumber });
        await cleanDocCmd.ExecuteNonQueryAsync(ct);

        await using var deleteCmd = new SqlCommand(@"
            DELETE FROM [dms].[DocumentIndex]
            WHERE [iDocIndexId] = @iDocIndexId", (SqlConnection)connection);
        deleteCmd.Parameters.Add(new SqlParameter("@iDocIndexId", SqlDbType.Int) { Value = docIndexId });

        var rows = await deleteCmd.ExecuteNonQueryAsync(ct);
        return rows > 0
            ? (true, "Document index deleted successfully.")
            : (false, "Failed to delete document index.");
    }

    public async Task<ScannedByStatsReportResult> GetScannedByStatsAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        string? searchText = null,
        DateTime? exactScanDate = null,
        int? createdBy = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_Reports_GetScannedByStats]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };
            AddScannedByStatsParameters(cmd, fromDate, toDate, searchText, exactScanDate, createdBy);
            return await ReadScannedByStatsAsync(cmd, ct);
        }
        catch (SqlException)
        {
            // Resilient fallback if V059/V073 SP is not yet deployed (or if V058 columns are pending)
            const string fallbackSql = @"
                IF COL_LENGTH(N'[dms].[DocumentIndex]', N'sScanBy') IS NULL
                   OR COL_LENGTH(N'[dms].[DocumentIndex]', N'dtScanDate') IS NULL
                BEGIN
                    SELECT CAST(N'' AS NVARCHAR(150)) AS ScanBy, 0 AS TotalFilesScanned, 0 AS TotalPagesScanned, 0 AS ActiveScanDays, CAST(NULL AS DATE) AS FirstScanDate, CAST(NULL AS DATE) AS LastScanDate, CAST(NULL AS NVARCHAR(150)) AS ZoneName, CAST(NULL AS NVARCHAR(150)) AS BlockName WHERE 1 = 0;
                    SELECT CAST(NULL AS DATE) AS ScanDate, CAST(N'' AS NVARCHAR(150)) AS ScanBy, 0 AS FilesScanned, 0 AS PagesScanned, CAST(NULL AS NVARCHAR(150)) AS ZoneName, CAST(NULL AS NVARCHAR(150)) AS BlockName WHERE 1 = 0;
                    RETURN;
                END

                DECLARE @sql NVARCHAR(MAX) = N'
                DECLARE @trimmedSearch NVARCHAR(150) = NULLIF(LTRIM(RTRIM(@pSearch)), N'''');

                ;WITH DocPageSums AS (
                    SELECT
                        d.iDocIndexId,
                        d.sFileNumber,
                        SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) AS TotalDocPages
                    FROM [dms].[Documents] d WITH (NOLOCK)
                    WHERE d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                    GROUP BY d.iDocIndexId, d.sFileNumber
                ),
                Filtered AS (
                    SELECT
                        COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''''), N''Not Specified'') AS ScanBy,
                        CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) AS ScanDate,
                        ISNULL(dp1.TotalDocPages, ISNULL(dp2.TotalDocPages, 1)) AS PageCount,
                        z.sZoneName AS ZoneName,
                        CASE
                            WHEN w.sWardName IS NOT NULL THEN REPLACE(w.sWardName, N''Ward'', N''Block'')
                            ELSE NULL
                        END AS BlockName
                    FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
                    LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON z.iZoneId = idx.iZoneId
                    LEFT JOIN [master].[Ward] w WITH (NOLOCK) ON w.iWardId = idx.iWardId
                    LEFT JOIN DocPageSums dp1 ON dp1.iDocIndexId = idx.iDocIndexId
                    LEFT JOIN DocPageSums dp2 ON dp2.sFileNumber = idx.sFileNumber AND dp1.iDocIndexId IS NULL
                    WHERE idx.[bIsActive] = 1
                      AND (@pCreatedBy IS NULL OR idx.[iCreatedBy] = @pCreatedBy)
                      AND (@trimmedSearch IS NULL OR COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''''), N''Not Specified'') LIKE N''%'' + @trimmedSearch + N''%'')
                      AND (
                            (@pExactDate IS NOT NULL AND CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) = @pExactDate)
                            OR (
                                @pExactDate IS NULL
                                AND (@pFromDate IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) >= @pFromDate)
                                AND (@pToDate   IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) <= @pToDate)
                            )
                          )
                )
                SELECT ScanBy, COUNT(*) AS TotalFilesScanned, SUM(PageCount) AS TotalPagesScanned, COUNT(DISTINCT ScanDate) AS ActiveScanDays, MIN(ScanDate) AS FirstScanDate, MAX(ScanDate) AS LastScanDate, ZoneName, BlockName
                FROM Filtered
                GROUP BY ScanBy, ZoneName, BlockName
                ORDER BY TotalFilesScanned DESC, ScanBy ASC;

                ;WITH DocPageSums AS (
                    SELECT
                        d.iDocIndexId,
                        d.sFileNumber,
                        SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) AS TotalDocPages
                    FROM [dms].[Documents] d WITH (NOLOCK)
                    WHERE d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                    GROUP BY d.iDocIndexId, d.sFileNumber
                ),
                Filtered AS (
                    SELECT
                        COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''''), N''Not Specified'') AS ScanBy,
                        CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) AS ScanDate,
                        ISNULL(dp1.TotalDocPages, ISNULL(dp2.TotalDocPages, 1)) AS PageCount,
                        z.sZoneName AS ZoneName,
                        CASE
                            WHEN w.sWardName IS NOT NULL THEN REPLACE(w.sWardName, N''Ward'', N''Block'')
                            ELSE NULL
                        END AS BlockName
                    FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
                    LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON z.iZoneId = idx.iZoneId
                    LEFT JOIN [master].[Ward] w WITH (NOLOCK) ON w.iWardId = idx.iWardId
                    LEFT JOIN DocPageSums dp1 ON dp1.iDocIndexId = idx.iDocIndexId
                    LEFT JOIN DocPageSums dp2 ON dp2.sFileNumber = idx.sFileNumber AND dp1.iDocIndexId IS NULL
                    WHERE idx.[bIsActive] = 1
                      AND (@pCreatedBy IS NULL OR idx.[iCreatedBy] = @pCreatedBy)
                      AND (@trimmedSearch IS NULL OR COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''''), N''Not Specified'') LIKE N''%'' + @trimmedSearch + N''%'')
                      AND (
                            (@pExactDate IS NOT NULL AND CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) = @pExactDate)
                            OR (
                                @pExactDate IS NULL
                                AND (@pFromDate IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) >= @pFromDate)
                                AND (@pToDate   IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) <= @pToDate)
                            )
                          )
                )
                SELECT ScanDate, ScanBy, COUNT(*) AS FilesScanned, SUM(PageCount) AS PagesScanned, ZoneName, BlockName
                FROM Filtered
                GROUP BY ScanDate, ScanBy, ZoneName, BlockName
                ORDER BY CASE WHEN ScanDate IS NULL THEN 1 ELSE 0 END ASC, ScanDate DESC, FilesScanned DESC, ScanBy ASC;';

                EXEC sp_executesql
                    @sql,
                    N'@pFromDate DATE, @pToDate DATE, @pSearch NVARCHAR(150), @pExactDate DATE, @pCreatedBy INT',
                    @pFromDate = @dtFromDate,
                    @pToDate = @dtToDate,
                    @pSearch = @sSearch,
                    @pExactDate = @dtExactScanDate,
                    @pCreatedBy = @iCreatedBy;";

            await using var fallbackCmd = new SqlCommand(fallbackSql, (SqlConnection)connection);
            AddScannedByStatsParameters(fallbackCmd, fromDate, toDate, searchText, exactScanDate, createdBy);
            return await ReadScannedByStatsAsync(fallbackCmd, ct);
        }
    }

    private static void AddScannedByStatsParameters(
        SqlCommand cmd,
        DateTime? fromDate,
        DateTime? toDate,
        string? searchText,
        DateTime? exactScanDate,
        int? createdBy)
    {
        cmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sSearch", SqlDbType.NVarChar, 150) { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : searchText.Trim() });
        cmd.Parameters.Add(new SqlParameter("@dtExactScanDate", SqlDbType.Date) { Value = (object?)exactScanDate?.Date ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@iCreatedBy", SqlDbType.Int) { Value = (object?)createdBy ?? DBNull.Value });
    }

    private static async Task<ScannedByStatsReportResult> ReadScannedByStatsAsync(SqlCommand cmd, CancellationToken ct)
    {
        var byScanner = new List<ScannedByPersonStatRecord>();
        var byDateAndScanner = new List<ScannedByDateStatRecord>();

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var totalPagesOrd = GetOptionalOrdinal(reader, "TotalPagesScanned");
        var activeDaysOrd = GetOptionalOrdinal(reader, "ActiveScanDays");
        var firstDateOrd = GetOptionalOrdinal(reader, "FirstScanDate");
        var lastDateOrd = GetOptionalOrdinal(reader, "LastScanDate");
        var zoneNameOrd = GetOptionalOrdinal(reader, "ZoneName");
        var blockNameOrd = GetOptionalOrdinal(reader, "BlockName");

        while (await reader.ReadAsync(ct))
        {
            var scanBy = reader.IsDBNull(0) ? "Not Specified" : reader.GetString(0);
            var totalFiles = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
            var totalPages = totalPagesOrd.HasValue && !reader.IsDBNull(totalPagesOrd.Value)
                ? Convert.ToInt32(reader.GetValue(totalPagesOrd.Value))
                : totalFiles;

            var activeDays = activeDaysOrd.HasValue && !reader.IsDBNull(activeDaysOrd.Value)
                ? reader.GetInt32(activeDaysOrd.Value)
                : (reader.FieldCount > 2 && !reader.IsDBNull(2) ? reader.GetInt32(2) : 0);

            DateTime? firstDate = firstDateOrd.HasValue && !reader.IsDBNull(firstDateOrd.Value)
                ? reader.GetDateTime(firstDateOrd.Value)
                : (reader.FieldCount > 3 && !reader.IsDBNull(3) ? reader.GetDateTime(3) : null);

            DateTime? lastDate = lastDateOrd.HasValue && !reader.IsDBNull(lastDateOrd.Value)
                ? reader.GetDateTime(lastDateOrd.Value)
                : (reader.FieldCount > 4 && !reader.IsDBNull(4) ? reader.GetDateTime(4) : null);

            var zoneName = zoneNameOrd.HasValue && !reader.IsDBNull(zoneNameOrd.Value)
                ? reader.GetString(zoneNameOrd.Value)
                : null;

            var blockName = blockNameOrd.HasValue && !reader.IsDBNull(blockNameOrd.Value)
                ? reader.GetString(blockNameOrd.Value)
                : null;

            byScanner.Add(new ScannedByPersonStatRecord(scanBy, totalFiles, totalPages, activeDays, firstDate, lastDate, zoneName, blockName));
        }

        if (await reader.NextResultAsync(ct))
        {
            var pagesScannedOrd = GetOptionalOrdinal(reader, "PagesScanned");
            var dateZoneOrd = GetOptionalOrdinal(reader, "ZoneName");
            var dateBlockOrd = GetOptionalOrdinal(reader, "BlockName");
            while (await reader.ReadAsync(ct))
            {
                DateTime? scanDate = reader.IsDBNull(0) ? null : reader.GetDateTime(0);
                var scanBy = reader.IsDBNull(1) ? "Not Specified" : reader.GetString(1);
                var count = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
                var pages = pagesScannedOrd.HasValue && !reader.IsDBNull(pagesScannedOrd.Value)
                    ? Convert.ToInt32(reader.GetValue(pagesScannedOrd.Value))
                    : count;
                var zoneName = dateZoneOrd.HasValue && !reader.IsDBNull(dateZoneOrd.Value)
                    ? reader.GetString(dateZoneOrd.Value)
                    : null;
                var blockName = dateBlockOrd.HasValue && !reader.IsDBNull(dateBlockOrd.Value)
                    ? reader.GetString(dateBlockOrd.Value)
                    : null;
                byDateAndScanner.Add(new ScannedByDateStatRecord(scanDate, scanBy, count, pages, zoneName, blockName));
            }
        }

        return new ScannedByStatsReportResult(byScanner, byDateAndScanner);
    }

    public async Task<ScannedFilesPagedResult> GetScannedFileListAsync(
        string? scanBy,
        DateTime? scanDate,
        DateTime? fromDate,
        DateTime? toDate,
        string? searchText,
        int page,
        int pageSize,
        int? createdBy = null,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Max(1, pageSize);

        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        try
        {
            await using var cmd = new SqlCommand("[dms].[sp_Reports_GetScannedFileList]", (SqlConnection)connection)
            {
                CommandType = CommandType.StoredProcedure
            };
            AddScannedFileListParameters(cmd, scanBy, scanDate, fromDate, toDate, searchText, page, pageSize, createdBy);
            return await ReadScannedFileListAsync(cmd, page, pageSize, ct);
        }
        catch (SqlException)
        {
            // Resilient fallback query if V068 SP is not yet deployed
            const string fallbackSql = @"
                DECLARE @offset INT = (@iPageNumber - 1) * @iPageSize;
                DECLARE @trimmedSearch NVARCHAR(150) = NULLIF(LTRIM(RTRIM(@sSearchText)), N'');
                DECLARE @trimmedScanBy NVARCHAR(150) = NULLIF(LTRIM(RTRIM(@sScanBy)), N'');

                ;WITH DocPages AS (
                    SELECT
                        d.iDocIndexId,
                        d.sFileNumber,
                        MAX(d.iDocId) AS iDocId,
                        SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) AS PageCount
                    FROM [dms].[Documents] d WITH (NOLOCK)
                    WHERE d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                    GROUP BY d.iDocIndexId, d.sFileNumber
                ),
                Filtered AS (
                    SELECT
                        idx.iDocIndexId,
                        idx.sFileNumber,
                        idx.sFileName,
                        idx.iYear,
                        idx.iDepartmentId,
                        d.sDepartmentName,
                        idx.iZoneId,
                        z.sZoneName,
                        idx.iWardId,
                        CASE
                            WHEN w.sWardName IS NOT NULL THEN REPLACE(w.sWardName, N'Ward', N'Block')
                            ELSE NULL
                        END AS sWardName,
                        COALESCE(NULLIF(LTRIM(RTRIM(idx.sScanBy)), N''), N'Not Specified') AS sScanBy,
                        COALESCE(idx.dtScanDate, idx.dtDocReceivedDate, idx.dtCreatedDate) AS dtScanDate,
                        ISNULL(dp1.PageCount, ISNULL(dp2.PageCount, 1)) AS iPageCount,
                        COALESCE(dp1.iDocId, dp2.iDocId) AS iDocId,
                        idx.dtCreatedDate
                    FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
                    LEFT JOIN [master].[Department] d WITH (NOLOCK) ON idx.iDepartmentId = d.iDepartmentId
                    LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON idx.iZoneId = z.iZoneId
                    LEFT JOIN [master].[Ward] w WITH (NOLOCK) ON idx.iWardId = w.iWardId
                    LEFT JOIN DocPages dp1 ON dp1.iDocIndexId = idx.iDocIndexId
                    LEFT JOIN DocPages dp2 ON dp2.sFileNumber = idx.sFileNumber AND dp1.iDocIndexId IS NULL
                    WHERE idx.bIsActive = 1
                      AND (@iCreatedBy IS NULL OR idx.iCreatedBy = @iCreatedBy)
                      AND (
                          @trimmedScanBy IS NULL
                          OR @trimmedScanBy = N'all'
                          OR COALESCE(NULLIF(LTRIM(RTRIM(idx.sScanBy)), N''), N'Not Specified') = @trimmedScanBy
                      )
                      AND (
                          (@dtScanDate IS NOT NULL AND CAST(COALESCE(idx.dtScanDate, idx.dtDocReceivedDate, idx.dtCreatedDate) AS DATE) = @dtScanDate)
                          OR (
                              @dtScanDate IS NULL
                              AND (@dtFromDate IS NULL OR CAST(COALESCE(idx.dtScanDate, idx.dtDocReceivedDate, idx.dtCreatedDate) AS DATE) >= @dtFromDate)
                              AND (@dtToDate   IS NULL OR CAST(COALESCE(idx.dtScanDate, idx.dtDocReceivedDate, idx.dtCreatedDate) AS DATE) <= @dtToDate)
                          )
                      )
                      AND (
                          @trimmedSearch IS NULL
                          OR idx.sFileNumber LIKE N'%' + @trimmedSearch + N'%'
                          OR idx.sFileName LIKE N'%' + @trimmedSearch + N'%'
                          OR z.sZoneName LIKE N'%' + @trimmedSearch + N'%'
                          OR w.sWardName LIKE N'%' + @trimmedSearch + N'%'
                          OR d.sDepartmentName LIKE N'%' + @trimmedSearch + N'%'
                      )
                )
                SELECT
                    COUNT(1) OVER() AS TotalCount,
                    SUM(iPageCount) OVER() AS TotalPages,
                    iDocIndexId,
                    sFileNumber,
                    sFileName,
                    iPageCount,
                    sScanBy,
                    dtScanDate,
                    iZoneId,
                    sZoneName,
                    iWardId,
                    sWardName,
                    iDepartmentId,
                    sDepartmentName,
                    iYear,
                    CASE WHEN iDocId IS NOT NULL THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS bHasDocument,
                    iDocId
                FROM Filtered
                ORDER BY dtScanDate DESC, iDocIndexId DESC
                OFFSET @offset ROWS
                FETCH NEXT @iPageSize ROWS ONLY;";

            await using var fallbackCmd = new SqlCommand(fallbackSql, (SqlConnection)connection);
            AddScannedFileListParameters(fallbackCmd, scanBy, scanDate, fromDate, toDate, searchText, page, pageSize, createdBy);
            return await ReadScannedFileListAsync(fallbackCmd, page, pageSize, ct);
        }
    }

    private static void AddScannedFileListParameters(
        SqlCommand cmd,
        string? scanBy,
        DateTime? scanDate,
        DateTime? fromDate,
        DateTime? toDate,
        string? searchText,
        int page,
        int pageSize,
        int? createdBy)
    {
        cmd.Parameters.Add(new SqlParameter("@sScanBy", SqlDbType.NVarChar, 150) { Value = string.IsNullOrWhiteSpace(scanBy) ? DBNull.Value : scanBy.Trim() });
        cmd.Parameters.Add(new SqlParameter("@dtScanDate", SqlDbType.Date) { Value = (object?)scanDate?.Date ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@dtFromDate", SqlDbType.Date) { Value = (object?)fromDate?.Date ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@dtToDate", SqlDbType.Date) { Value = (object?)toDate?.Date ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@sSearchText", SqlDbType.NVarChar, 150) { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : searchText.Trim() });
        cmd.Parameters.Add(new SqlParameter("@iPageNumber", SqlDbType.Int) { Value = page });
        cmd.Parameters.Add(new SqlParameter("@iPageSize", SqlDbType.Int) { Value = pageSize });
        cmd.Parameters.Add(new SqlParameter("@iCreatedBy", SqlDbType.Int) { Value = (object?)createdBy ?? DBNull.Value });
    }

    private static async Task<ScannedFilesPagedResult> ReadScannedFileListAsync(SqlCommand cmd, int page, int pageSize, CancellationToken ct)
    {
        var items = new List<ScannedFileRecord>();
        int totalCount = 0;
        int totalPages = 0;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var totalCountOrd = GetOptionalOrdinal(reader, "TotalCount");
        var totalPagesOrd = GetOptionalOrdinal(reader, "TotalPages");
        var docIndexIdOrd = GetOptionalOrdinal(reader, "iDocIndexId");
        var fileNumberOrd = GetOptionalOrdinal(reader, "sFileNumber");
        var fileNameOrd = GetOptionalOrdinal(reader, "sFileName");
        var pageCountOrd = GetOptionalOrdinal(reader, "iPageCount");
        var scanByOrd = GetOptionalOrdinal(reader, "sScanBy");
        var scanDateOrd = GetOptionalOrdinal(reader, "dtScanDate");
        var zoneIdOrd = GetOptionalOrdinal(reader, "iZoneId");
        var zoneNameOrd = GetOptionalOrdinal(reader, "sZoneName");
        var wardIdOrd = GetOptionalOrdinal(reader, "iWardId");
        var wardNameOrd = GetOptionalOrdinal(reader, "sWardName");
        var deptIdOrd = GetOptionalOrdinal(reader, "iDepartmentId");
        var deptNameOrd = GetOptionalOrdinal(reader, "sDepartmentName");
        var yearOrd = GetOptionalOrdinal(reader, "iYear");
        var hasDocOrd = GetOptionalOrdinal(reader, "bHasDocument");
        var docIdOrd = GetOptionalOrdinal(reader, "iDocId");

        while (await reader.ReadAsync(ct))
        {
            if (totalCount == 0 && totalCountOrd.HasValue && !reader.IsDBNull(totalCountOrd.Value))
            {
                totalCount = reader.GetInt32(totalCountOrd.Value);
            }
            if (totalPages == 0 && totalPagesOrd.HasValue && !reader.IsDBNull(totalPagesOrd.Value))
            {
                totalPages = Convert.ToInt32(reader.GetValue(totalPagesOrd.Value));
            }

            var docIndexId = docIndexIdOrd.HasValue && !reader.IsDBNull(docIndexIdOrd.Value) ? reader.GetInt32(docIndexIdOrd.Value) : 0;
            var fileNumber = fileNumberOrd.HasValue && !reader.IsDBNull(fileNumberOrd.Value) ? reader.GetString(fileNumberOrd.Value) : string.Empty;
            var fileName = fileNameOrd.HasValue && !reader.IsDBNull(fileNameOrd.Value) ? reader.GetString(fileNameOrd.Value) : string.Empty;
            var pageCount = pageCountOrd.HasValue && !reader.IsDBNull(pageCountOrd.Value) ? Convert.ToInt32(reader.GetValue(pageCountOrd.Value)) : 1;
            var scanBy = scanByOrd.HasValue && !reader.IsDBNull(scanByOrd.Value) ? reader.GetString(scanByOrd.Value) : null;

            DateTimeOffset? scanDate = null;
            if (scanDateOrd.HasValue && !reader.IsDBNull(scanDateOrd.Value))
            {
                var val = reader.GetValue(scanDateOrd.Value);
                if (val is DateTimeOffset dto) scanDate = dto;
                else if (val is DateTime dt) scanDate = new DateTimeOffset(dt, TimeSpan.Zero);
            }

            int? zoneId = zoneIdOrd.HasValue && !reader.IsDBNull(zoneIdOrd.Value) ? reader.GetInt32(zoneIdOrd.Value) : null;
            string? zoneName = zoneNameOrd.HasValue && !reader.IsDBNull(zoneNameOrd.Value) ? reader.GetString(zoneNameOrd.Value) : null;
            int? wardId = wardIdOrd.HasValue && !reader.IsDBNull(wardIdOrd.Value) ? reader.GetInt32(wardIdOrd.Value) : null;
            string? wardName = wardNameOrd.HasValue && !reader.IsDBNull(wardNameOrd.Value) ? reader.GetString(wardNameOrd.Value) : null;
            int? deptId = deptIdOrd.HasValue && !reader.IsDBNull(deptIdOrd.Value) ? reader.GetInt32(deptIdOrd.Value) : null;
            string? deptName = deptNameOrd.HasValue && !reader.IsDBNull(deptNameOrd.Value) ? reader.GetString(deptNameOrd.Value) : null;
            int? year = yearOrd.HasValue && !reader.IsDBNull(yearOrd.Value) ? reader.GetInt32(yearOrd.Value) : null;
            bool hasDoc = hasDocOrd.HasValue && !reader.IsDBNull(hasDocOrd.Value) && reader.GetBoolean(hasDocOrd.Value);
            int? docId = docIdOrd.HasValue && !reader.IsDBNull(docIdOrd.Value) ? reader.GetInt32(docIdOrd.Value) : null;

            items.Add(new ScannedFileRecord(
                docIndexId,
                fileNumber,
                fileName,
                pageCount,
                scanBy,
                scanDate,
                zoneId,
                zoneName,
                wardId,
                wardName,
                deptId,
                deptName,
                year,
                hasDoc,
                docId,
                totalCount,
                totalPages
            ));
        }

        if (totalCount == 0) totalCount = items.Count;
        if (totalPages == 0) totalPages = items.Sum(i => i.PageCount);

        return new ScannedFilesPagedResult(items, totalCount, totalPages, page, pageSize);
    }

    private static int? GetOptionalOrdinal(System.Data.Common.DbDataReader reader, string columnName)
    {
        for (var i = 0; i < reader.FieldCount; i++)
        {
            if (string.Equals(reader.GetName(i), columnName, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return null;
    }
}
