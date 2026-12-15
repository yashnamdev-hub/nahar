-- ============================================================================
-- Migration: V063__all_reports_and_scanned_by_procedures.sql
-- Description:
--   Complete, idempotent script for all Scan By Tracking and DMS Reports:
--   1. Ensures [sScanBy] & [dtScanDate] columns & index exist on DocumentIndex & Documents
--   2. Creates/Updates [dms].[sp_Reports_GetScannedByStats] (Scanner stats & date breakdown)
--   3. Creates/Updates [dms].[sp_GetSupervisorList] (Registry tracking with Scan By & Block name)
--   4. Creates/Updates [dms].[sp_Admin_GetUserProductivityReport] (User Productivity & Page Counts)
--   5. Creates/Updates [dms].[sp_Reports_GetDepartmentProgress] (Department Progress Report)
--   6. Creates/Updates [dms].[sp_Reports_GetDailyIntakeVsRejection] (Daily Intake vs Rejection)
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. Ensure Scan By & Scan Date columns exist
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'sScanBy')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [sScanBy] NVARCHAR(150) NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'dtScanDate')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [dtScanDate] DATETIMEOFFSET NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentIndex_dtScanDate' AND object_id = OBJECT_ID(N'[dms].[DocumentIndex]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentIndex_dtScanDate]
    ON [dms].[DocumentIndex] ([dtScanDate])
    WHERE [dtScanDate] IS NOT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[Documents]') AND name = N'sScanBy')
BEGIN
    ALTER TABLE [dms].[Documents] ADD [sScanBy] NVARCHAR(150) NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[Documents]') AND name = N'dtScanDate')
BEGIN
    ALTER TABLE [dms].[Documents] ADD [dtScanDate] DATETIMEOFFSET NULL;
END
GO

-- ============================================================================
-- 2. Stored Procedure: [dms].[sp_Reports_GetScannedByStats]
-- ============================================================================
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

    -- Resultset 1: Summary grouped by Scanner Person
    ;WITH Filtered AS (
        SELECT
            COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') AS ScanBy,
            CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) AS ScanDate
        FROM [dms].[DocumentIndex] idx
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
        ScanBy,
        COUNT(*) AS TotalFilesScanned,
        COUNT(DISTINCT ScanDate) AS ActiveScanDays,
        MIN(ScanDate) AS FirstScanDate,
        MAX(ScanDate) AS LastScanDate
    FROM Filtered
    GROUP BY ScanBy
    ORDER BY TotalFilesScanned DESC, ScanBy ASC;

    -- Resultset 2: Date-wise and Scanner-wise Breakdown
    ;WITH Filtered AS (
        SELECT
            COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') AS ScanBy,
            CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) AS ScanDate
        FROM [dms].[DocumentIndex] idx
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
        COUNT(*) AS FilesScanned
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
-- 3. Stored Procedure: [dms].[sp_GetSupervisorList]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_GetSupervisorList]
    @sSearchTerm        NVARCHAR(100) = NULL,
    @iDepartmentId      INT = NULL,
    @iCategoryId        INT = NULL,
    @dtFromDate         DATETIME2 = NULL,
    @dtToDate           DATETIME2 = NULL,
    @iPageNumber        INT = 1,
    @iPageSize          INT = 20,
    @bPendingUploadOnly BIT = NULL,
    @iCreatedBy         INT = NULL,
    @iWardId            INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @iPageNumber = ISNULL(@iPageNumber, 1);
    SET @iPageSize   = ISNULL(@iPageSize, 20);

    IF @iPageNumber < 1 SET @iPageNumber = 1;
    IF @iPageSize < 1   SET @iPageSize = 20;

    DECLARE @iOffset INT = (@iPageNumber - 1) * @iPageSize;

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
        ISNULL(c.[sCategoryName], N'—') AS sCategoryName,
        idx.[iZoneId],
        z.[sZoneName],
        idx.[iWardId],
        CASE
            WHEN w.[sWardName] IS NOT NULL THEN REPLACE(w.[sWardName], N'Ward', N'Block')
            ELSE NULL
        END AS sWardName,
        idx.[dtDocReceivedDate],
        idx.[dtDocReturnDate],
        idx.[sScanBy],
        idx.[dtScanDate],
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
            OR LTRIM(RTRIM(@sSearchTerm)) = N''
            OR idx.[sFileNumber] LIKE N'%' + @sSearchTerm + N'%'
            OR idx.[sFileName] LIKE N'%' + @sSearchTerm + N'%'
            OR idx.[sScanBy] LIKE N'%' + @sSearchTerm + N'%'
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
    FETCH NEXT @iPageSize ROWS ONLY;
END;
GO

-- ============================================================================
-- 4. Stored Procedure: [dms].[sp_Admin_GetUserProductivityReport]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Admin_GetUserProductivityReport]
    @dtFromDate    DATE = NULL,
    @dtToDate      DATE = NULL,
    @iUserId       INT = NULL,
    @iRoleId       INT = NULL,
    @iDepartmentId INT = NULL,
    @iZoneId       INT = NULL,
    @bIsActive     BIT = NULL,
    @sSearchText   NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TodayStart DATETIMEOFFSET =
        CAST(CAST(SYSDATETIMEOFFSET() AS DATE) AS DATETIMEOFFSET);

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
            (
                SELECT MAX(lh.dtLoginAt) 
                FROM [Adt].[LoginHistory] lh 
                WHERE lh.iUserId = u.iUserId AND (lh.bIsSuccess = 1 OR lh.bIsSuccess IS NULL)
            )
        ) AS LastLoginAt,

        -- 1. Total files uploaded / created by user
        ISNULL((
            SELECT COUNT(*) 
            FROM [dms].[Documents] d
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS UploadedFilesCount,

        -- 2. Total pages scanned / uploaded by user so far
        ISNULL((
            SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)))
            FROM [dms].[Documents] d
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS TotalScannedPages,

        -- 3. Pages done Today by user
        ISNULL((
            SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)))
            FROM [dms].[Documents] d
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND d.dtCreatedDate >= @TodayStart
        ), 0) AS PagesToday,

        -- 4. Approved files uploaded by user
        ISNULL((
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
                   OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS ApprovedFilesCount,

        -- 5. Approved pages count
        ISNULL((
            SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)))
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
                   OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS ApprovedPages,

        -- 6. Rejected files uploaded by user
        ISNULL((
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') 
                   OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS RejectedFilesCount,

        -- 7. Rejected pages count
        ISNULL((
            SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)))
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') 
                   OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS RejectedPages,

        -- 8. Pending files count
        ISNULL((
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') 
                   OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata')
                   OR d.iStatusId IN (16, 20, 21))
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS PendingFilesCount,

        -- 9. Pending pages count
        ISNULL((
            SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)))
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') 
                   OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata')
                   OR d.iStatusId IN (16, 20, 21))
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS PendingPages,

        -- 10. Checker reviewed files count
        ISNULL((
            SELECT COUNT(DISTINCT r.iDocId)
            FROM [dms].[AgencyCheckerReviews] r
            WHERE r.iCheckerUserId = u.iUserId
              AND (@dtFromDate IS NULL OR r.dtReviewedAt >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR r.dtReviewedAt < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS CheckerReviewedFiles,

        -- 11. Checker reviewed pages count
        ISNULL((
            SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)))
            FROM [dms].[AgencyCheckerReviews] r
            INNER JOIN [dms].[Documents] d ON r.iDocId = d.iDocId
            WHERE r.iCheckerUserId = u.iUserId
              AND (@dtFromDate IS NULL OR r.dtReviewedAt >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR r.dtReviewedAt < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS CheckerReviewedPages

    FROM [master].[User] u
    LEFT JOIN [master].[Role] r ON u.iRoleId = r.iRoleId
    LEFT JOIN [master].[Department] dpt ON u.iDepartmentId = dpt.iDepartmentId
    LEFT JOIN [master].[Zone] z ON u.iZoneId = z.iZoneId
    WHERE (@iUserId IS NULL OR u.iUserId = @iUserId)
      AND (@iRoleId IS NULL OR u.iRoleId = @iRoleId)
      AND (@iDepartmentId IS NULL OR u.iDepartmentId = @iDepartmentId)
      AND (@iZoneId IS NULL OR u.iZoneId = @iZoneId)
      AND (@bIsActive IS NULL OR u.bIsActive = @bIsActive)
      AND (
            @sSearchText IS NULL 
            OR u.sFullName LIKE '%' + @sSearchText + '%' 
            OR u.sUserName LIKE '%' + @sSearchText + '%'
            OR u.sPhone LIKE '%' + @sSearchText + '%'
            OR u.sEmail LIKE '%' + @sSearchText + '%'
          )
    ORDER BY u.sFullName ASC;
END;
GO

-- ============================================================================
-- 5. Stored Procedure: [dms].[sp_Reports_GetDepartmentProgress]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Reports_GetDepartmentProgress]
    @dtFromDate DATE = NULL,
    @dtToDate   DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        dpt.iDepartmentId AS DepartmentId,
        dpt.sDepartmentName AS DepartmentName,
        
        COUNT(d.iDocId) AS TotalFiles,
        ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS TotalPages,

        COUNT(CASE WHEN (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
                     OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')) THEN 1 END) AS ApprovedFiles,
        ISNULL(SUM(CASE WHEN (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
                          OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS ApprovedPages,

        COUNT(CASE WHEN (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') 
                     OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')) THEN 1 END) AS RejectedFiles,
        ISNULL(SUM(CASE WHEN (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') 
                          OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS RejectedPages,

        COUNT(CASE WHEN (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') 
                     OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') 
                     OR d.iStatusId IN (16, 20, 21)) THEN 1 END) AS PendingFiles,
        ISNULL(SUM(CASE WHEN (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') 
                          OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') 
                          OR d.iStatusId IN (16, 20, 21)) THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS PendingPages,

        CAST(CASE WHEN COUNT(d.iDocId) > 0 
                  THEN (CAST(COUNT(CASE WHEN (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
                                           OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')) THEN 1 END) AS DECIMAL(10,2)) / COUNT(d.iDocId)) * 100.0
                  ELSE 0.0 END AS DECIMAL(5, 2)) AS CompletionRate

    FROM [master].[Department] dpt
    LEFT JOIN [dms].[Documents] d 
        ON dpt.iDepartmentId = d.iDepartmentId 
        AND d.bIsActive = 1 
        AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
        AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
    LEFT JOIN [master].[Status] s 
        ON d.iStatusId = s.iStatusId
    WHERE dpt.bIsActive = 1
    GROUP BY dpt.iDepartmentId, dpt.sDepartmentName
    ORDER BY TotalFiles DESC, dpt.sDepartmentName ASC;
END;
GO

-- ============================================================================
-- 6. Stored Procedure: [dms].[sp_Reports_GetDailyIntakeVsRejection]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Reports_GetDailyIntakeVsRejection]
    @dtFromDate    DATE = NULL,
    @dtToDate      DATE = NULL,
    @iDepartmentId INT = NULL,
    @iZoneId       INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @dtFromDate IS NULL SET @dtFromDate = DATEADD(DAY, -29, CAST(SYSDATETIMEOFFSET() AS DATE));
    IF @dtToDate IS NULL SET @dtToDate = CAST(SYSDATETIMEOFFSET() AS DATE);

    ;WITH DateSeries AS (
        SELECT @dtFromDate AS [Date]
        UNION ALL
        SELECT DATEADD(DAY, 1, [Date])
        FROM DateSeries
        WHERE [Date] < @dtToDate
    )
    SELECT
        cal.[Date],
        ISNULL(intake.FilesIntake, 0) AS FilesIntake,
        ISNULL(intake.PagesIntake, 0) AS PagesIntake,
        ISNULL(appr.ApprovedFiles, 0) AS ApprovedFiles,
        ISNULL(appr.ApprovedPages, 0) AS ApprovedPages,
        ISNULL(rej.RejectedFiles, 0) AS RejectedFiles,
        ISNULL(rej.RejectedPages, 0) AS RejectedPages,
        ISNULL(pend.PendingFiles, 0) AS PendingFiles,
        ISNULL(pend.PendingPages, 0) AS PendingPages
    FROM DateSeries cal
    OUTER APPLY (
        SELECT 
            COUNT(*) AS FilesIntake,
            ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS PagesIntake
        FROM [dms].[Documents] d
        WHERE CAST(d.dtCreatedDate AS DATE) = cal.[Date]
          AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
          AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId)
          AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)
    ) intake
    OUTER APPLY (
        SELECT 
            COUNT(*) AS ApprovedFiles,
            ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS ApprovedPages
        FROM [dms].[Documents] d
        LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
        WHERE CAST(d.dtCreatedDate AS DATE) = cal.[Date]
          AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
               OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
          AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
          AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId)
          AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)
    ) appr
    OUTER APPLY (
        SELECT 
            COUNT(*) AS RejectedFiles,
            ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS RejectedPages
        FROM [dms].[Documents] d
        LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
        WHERE CAST(d.dtCreatedDate AS DATE) = cal.[Date]
          AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') 
               OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
          AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
          AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId)
          AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)
    ) rej
    OUTER APPLY (
        SELECT 
            COUNT(*) AS PendingFiles,
            ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS PendingPages
        FROM [dms].[Documents] d
        LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
        WHERE CAST(d.dtCreatedDate AS DATE) = cal.[Date]
          AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') 
               OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata') 
               OR d.iStatusId IN (16, 20, 21))
          AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
          AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId)
          AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)
    ) pend
    ORDER BY cal.[Date] DESC
    OPTION (MAXRECURSION 366);
END;
GO
