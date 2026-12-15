-- ============================================================================
-- Migration: V073__add_zone_block_filter_to_scanned_by_reports.sql
-- Description:
--   Updates [dms].[sp_Reports_GetScannedByStats] to include ZoneName and
--   BlockName in both output resultsets (Summary by Scanner & Date-wise Breakdown).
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
-- [dms].[sp_Reports_GetScannedByStats] - Add ZoneName & BlockName to Output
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
            ISNULL(dp1.TotalDocPages, ISNULL(dp2.TotalDocPages, 1)) AS PageCount,
            z.sZoneName AS ZoneName,
            CASE
                WHEN w.sWardName IS NOT NULL THEN REPLACE(w.sWardName, N'Ward', N'Block')
                ELSE NULL
            END AS BlockName
        FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
        LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON z.iZoneId = idx.iZoneId
        LEFT JOIN [master].[Ward] w WITH (NOLOCK) ON w.iWardId = idx.iWardId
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
    -- Resultset 1: Summary grouped by Scanner Person, Zone, and Block
    SELECT
        ScanBy,
        COUNT(*) AS TotalFilesScanned,
        SUM(PageCount) AS TotalPagesScanned,
        COUNT(DISTINCT ScanDate) AS ActiveScanDays,
        MIN(ScanDate) AS FirstScanDate,
        MAX(ScanDate) AS LastScanDate,
        ZoneName,
        BlockName
    FROM Filtered
    GROUP BY ScanBy, ZoneName, BlockName
    ORDER BY TotalFilesScanned DESC, ScanBy ASC;

    -- Resultset 2: Date-wise and Scanner-wise Breakdown with Zone and Block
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
            ISNULL(dp1.TotalDocPages, ISNULL(dp2.TotalDocPages, 1)) AS PageCount,
            z.sZoneName AS ZoneName,
            CASE
                WHEN w.sWardName IS NOT NULL THEN REPLACE(w.sWardName, N'Ward', N'Block')
                ELSE NULL
            END AS BlockName
        FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
        LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON z.iZoneId = idx.iZoneId
        LEFT JOIN [master].[Ward] w WITH (NOLOCK) ON w.iWardId = idx.iWardId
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
        SUM(PageCount) AS PagesScanned,
        ZoneName,
        BlockName
    FROM Filtered
    GROUP BY ScanDate, ScanBy, ZoneName, BlockName
    ORDER BY
        CASE WHEN ScanDate IS NULL THEN 1 ELSE 0 END ASC,
        ScanDate DESC,
        FilesScanned DESC,
        ScanBy ASC;
END;
GO
