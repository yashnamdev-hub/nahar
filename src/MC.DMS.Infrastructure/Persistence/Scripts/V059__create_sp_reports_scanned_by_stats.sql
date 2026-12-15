-- ============================================================================
-- Migration: V059__create_sp_reports_scanned_by_stats.sql
-- Description:
--   Creates stored procedure [dms].[sp_Reports_GetScannedByStats] returning:
--     1. Scanner Person Summary (ScanBy, TotalFilesScanned, ActiveScanDays,
--        FirstScanDate, LastScanDate)
--     2. Date-wise & Scanner-wise Breakdown (ScanDate, ScanBy, FilesScanned)
--   Supports date range (@dtFromDate/@dtToDate), exact scan date (@dtExactScanDate),
--   scanner name search (@sSearch), and optional creator scoping (@iCreatedBy).
-- ============================================================================

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dms].[sp_Reports_GetScannedByStats]
    @dtFromDate      DATE = NULL,
    @dtToDate        DATE = NULL,
    @sSearch         NVARCHAR(150) = NULL,
    @dtExactScanDate DATE = NULL,
    @iCreatedBy      INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @trimmedSearch NVARCHAR(150) = NULLIF(LTRIM(RTRIM(@sSearch)), N'');

    ;WITH Filtered AS (
        SELECT
            COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') AS ScanBy,
            CAST(idx.[dtScanDate] AS DATE) AS ScanDate
        FROM [dms].[DocumentIndex] idx
        WHERE idx.[bIsActive] = 1
          AND (NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N'') IS NOT NULL OR idx.[dtScanDate] IS NOT NULL)
          AND (@iCreatedBy IS NULL OR idx.[iCreatedBy] = @iCreatedBy)
          AND (@trimmedSearch IS NULL OR COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') LIKE N'%' + @trimmedSearch + N'%')
          AND (
                (@dtExactScanDate IS NOT NULL AND CAST(idx.[dtScanDate] AS DATE) = @dtExactScanDate)
                OR (
                    @dtExactScanDate IS NULL
                    AND (@dtFromDate IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) >= @dtFromDate)
                    AND (@dtToDate   IS NULL OR CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) <= @dtToDate)
                )
              )
    )
    SELECT
        ScanBy,
        COUNT(*) AS TotalFilesScanned,
        COUNT(DISTINCT ScanDate) AS ActiveScanDays,
        MIN(ScanDate) AS FirstScanDate,
        MAX(ScanDate) AS LastScanDate
    FROM Filtered
    GROUP BY ScanBy
    ORDER BY TotalFilesScanned DESC, ScanBy ASC;

    ;WITH Filtered AS (
        SELECT
            COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') AS ScanBy,
            CAST(idx.[dtScanDate] AS DATE) AS ScanDate
        FROM [dms].[DocumentIndex] idx
        WHERE idx.[bIsActive] = 1
          AND (NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N'') IS NOT NULL OR idx.[dtScanDate] IS NOT NULL)
          AND (@iCreatedBy IS NULL OR idx.[iCreatedBy] = @iCreatedBy)
          AND (@trimmedSearch IS NULL OR COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') LIKE N'%' + @trimmedSearch + N'%')
          AND (
                (@dtExactScanDate IS NOT NULL AND CAST(idx.[dtScanDate] AS DATE) = @dtExactScanDate)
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
        COUNT(*) AS FilesScanned
    FROM Filtered
    GROUP BY ScanDate, ScanBy
    ORDER BY
        CASE WHEN ScanDate IS NULL THEN 1 ELSE 0 END ASC,
        ScanDate DESC,
        FilesScanned DESC,
        ScanBy ASC;
END
GO

