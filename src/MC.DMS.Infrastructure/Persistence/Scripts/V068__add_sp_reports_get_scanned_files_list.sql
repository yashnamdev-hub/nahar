-- ============================================================================
-- Migration: V068__add_sp_reports_get_scanned_files_list.sql
-- Description:
--   1. Ensures stored procedure [dms].[sp_Reports_GetScannedByStats] includes:
--      - TotalPagesScanned in Resultset 1 (grouped by Scanner Person)
--      - PagesScanned in Resultset 2 (Date-wise breakdown)
--   2. Creates stored procedure [dms].[sp_Reports_GetScannedFileList]:
--      - Provides an itemized list of all files scanned by a scanner person
--        (or scanned on a specific date / date range).
--      - Returns: Index Number (sFileNumber), File Name (sFileName), Pages (iPageCount),
--        Scanned By (sScanBy), Scanned Date (dtScanDate), Zone (sZoneName), Block (sWardName).
--      - Supports search, pagination, and full retrieval for Excel export.
-- ============================================================================

IF DB_NAME() NOT IN ('MunicipalCorporationLudhianaDB', 'mc_ludhiyana_db')
BEGIN
    IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'MunicipalCorporationLudhianaDB')
        USE [MunicipalCorporationLudhianaDB];
    ELSE IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'mc_ludhiyana_db')
        USE [mc_ludhiyana_db];
END;
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. [dms].[sp_Reports_GetScannedByStats] - Bulletproof Scanner Summary & Pages
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Reports_GetScannedByStats]
(
    @dtFromDate         DATE          = NULL,
    @dtToDate           DATE          = NULL,
    @sSearch            NVARCHAR(150) = NULL,
    @dtExactScanDate    DATE          = NULL,
    @iCreatedBy         INT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @trimmedSearch NVARCHAR(150) = NULLIF(LTRIM(RTRIM(@sSearch)), N'');

    -- Pre-aggregate document pages per index entry to avoid duplication on multiple revisions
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
            COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') AS ScanBy,
            CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) AS ScanDate,
            ISNULL(dp1.TotalDocPages, ISNULL(dp2.TotalDocPages, 1)) AS PageCount
        FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
        LEFT JOIN DocPageSums dp1 ON dp1.iDocIndexId = idx.iDocIndexId
        LEFT JOIN DocPageSums dp2 ON dp2.sFileNumber = idx.sFileNumber AND dp1.iDocIndexId IS NULL
        WHERE idx.[bIsActive] = 1
          AND (@iCreatedBy IS NULL OR idx.[iCreatedBy] = @iCreatedBy)
          AND (@trimmedSearch IS NULL OR COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') LIKE N'%' + @trimmedSearch + N'%')
          AND (
                (@dtExactScanDate IS NOT NULL AND CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) = @dtExactScanDate)
                OR (
                    @dtExactScanDate IS NULL
                    AND (@dtFromDate IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) >= @dtFromDate)
                    AND (@dtToDate   IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) <= @dtToDate)
                )
              )
    )
    -- Resultset 1: Summary grouped by Scanner Person
    SELECT
        ScanBy,
        COUNT(*) AS TotalFilesScanned,
        SUM(PageCount) AS TotalPagesScanned,
        COUNT(DISTINCT ScanDate) AS ActiveScanDays,
        MIN(ScanDate) AS FirstScanDate,
        MAX(ScanDate) AS LastScanDate
    FROM Filtered
    GROUP BY ScanBy
    ORDER BY TotalFilesScanned DESC, ScanBy ASC;

    -- Resultset 2: Date-wise and Scanner-wise Breakdown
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
            COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') AS ScanBy,
            CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) AS ScanDate,
            ISNULL(dp1.TotalDocPages, ISNULL(dp2.TotalDocPages, 1)) AS PageCount
        FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
        LEFT JOIN DocPageSums dp1 ON dp1.iDocIndexId = idx.iDocIndexId
        LEFT JOIN DocPageSums dp2 ON dp2.sFileNumber = idx.sFileNumber AND dp1.iDocIndexId IS NULL
        WHERE idx.[bIsActive] = 1
          AND (@iCreatedBy IS NULL OR idx.[iCreatedBy] = @iCreatedBy)
          AND (@trimmedSearch IS NULL OR COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') LIKE N'%' + @trimmedSearch + N'%')
          AND (
                (@dtExactScanDate IS NOT NULL AND CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) = @dtExactScanDate)
                OR (
                    @dtExactScanDate IS NULL
                    AND (@dtFromDate IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) >= @dtFromDate)
                    AND (@dtToDate   IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) <= @dtToDate)
                )
              )
    )
    SELECT
        ScanDate,
        ScanBy,
        COUNT(*) AS FilesScanned,
        SUM(PageCount) AS PagesScanned
    FROM Filtered
    GROUP BY ScanDate, ScanBy
    ORDER BY
        CASE WHEN ScanDate IS NULL THEN 1 ELSE 0 END ASC,
        ScanDate DESC,
        FilesScanned DESC,
        ScanBy ASC;
END;
GO

-- ============================================================================
-- 2. [dms].[sp_Reports_GetScannedFileList] - Itemized Files Drilled Down
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Reports_GetScannedFileList]
(
    @sScanBy            NVARCHAR(150) = NULL,
    @dtScanDate         DATE          = NULL,
    @dtFromDate         DATE          = NULL,
    @dtToDate           DATE          = NULL,
    @sSearchText        NVARCHAR(150) = NULL,
    @iPageNumber        INT           = 1,
    @iPageSize          INT           = 50,
    @iCreatedBy         INT           = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @iPageNumber = ISNULL(@iPageNumber, 1);
    SET @iPageSize   = ISNULL(@iPageSize, 50);
    IF @iPageNumber < 1 SET @iPageNumber = 1;
    IF @iPageSize < 1   SET @iPageSize = 50;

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
    FETCH NEXT @iPageSize ROWS ONLY;
END;
GO
