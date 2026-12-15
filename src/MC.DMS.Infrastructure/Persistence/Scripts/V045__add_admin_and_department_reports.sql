-- ============================================================================
-- Migration: V045__add_admin_and_department_reports.sql
-- Description: Stored procedures for:
--   1. [dms].[sp_Admin_GetUserProductivityReport] - User mobile, role, work status & pages done
--   2. [dms].[sp_Reports_GetDepartmentProgress] - Department-wise progress & page counts
--   3. [dms].[sp_Reports_GetDailyIntakeVsRejection] - Daily intake, approved, rejected & rates
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. [dms].[sp_Admin_GetUserProductivityReport]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Admin_GetUserProductivityReport]
    @dtFromDate DATE = NULL,
    @dtToDate DATE = NULL,
    @iRoleId INT = NULL,
    @iDepartmentId INT = NULL,
    @iZoneId INT = NULL,
    @bIsActive BIT = NULL,
    @sSearchText NVARCHAR(100) = NULL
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

        -- 5. Approved pages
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

        -- 6. Rejected files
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

        -- 7. Rejected pages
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

        -- 8. Pending files
        ISNULL((
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') 
                   OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review')
                   OR d.iStatusId IN (20, 21))
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS PendingFilesCount,

        -- 9. Pending pages
        ISNULL((
            SELECT SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)))
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (d.iCreatedBy = u.iUserId OR d.iUploadedBy = u.iUserId)
              AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') 
                   OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review')
                   OR d.iStatusId IN (20, 21))
              AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS PendingPages,

        -- 10. Checker reviews conducted by this user
        ISNULL((
            SELECT COUNT(*)
            FROM [dms].[AgencyCheckerReviews] r
            WHERE r.iCheckerUserId = u.iUserId
              AND (@dtFromDate IS NULL OR r.dtReviewedAt >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR r.dtReviewedAt < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ), 0) AS CheckerReviewedFiles,

        -- 11. Checker reviewed pages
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
    WHERE (@iRoleId IS NULL OR u.iRoleId = @iRoleId)
      AND (@iDepartmentId IS NULL OR u.iDepartmentId = @iDepartmentId)
      AND (@iZoneId IS NULL OR u.iZoneId = @iZoneId)
      AND (@bIsActive IS NULL OR u.bIsActive = @bIsActive)
      AND (@sSearchText IS NULL 
           OR u.sFullName LIKE '%' + @sSearchText + '%'
           OR u.sUserName LIKE '%' + @sSearchText + '%'
           OR u.sPhone LIKE '%' + @sSearchText + '%'
           OR u.sEmail LIKE '%' + @sSearchText + '%')
    ORDER BY u.sFullName ASC;
END;
GO

-- ============================================================================
-- 2. [dms].[sp_Reports_GetDepartmentProgress]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Reports_GetDepartmentProgress]
    @dtFromDate DATE = NULL,
    @dtToDate DATE = NULL,
    @iZoneId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        dpt.iDepartmentId AS DepartmentId,
        dpt.sDepartmentName AS DepartmentName,
        z.sZoneName AS ZoneName,

        -- Total Files
        COUNT(d.iDocId) AS TotalFiles,

        -- Total Pages
        ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS TotalPages,

        -- Approved Files
        COUNT(CASE WHEN (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
                         OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
                   THEN 1 END) AS ApprovedFiles,

        -- Approved Pages
        ISNULL(SUM(CASE WHEN (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
                              OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
                        THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS ApprovedPages,

        -- Rejected Files
        COUNT(CASE WHEN (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') 
                         OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
                   THEN 1 END) AS RejectedFiles,

        -- Rejected Pages
        ISNULL(SUM(CASE WHEN (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') 
                              OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
                        THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS RejectedPages,

        -- Pending Files
        COUNT(CASE WHEN (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') 
                         OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review')
                         OR d.iStatusId IN (20, 21))
                   THEN 1 END) AS PendingFiles,

        -- Pending Pages
        ISNULL(SUM(CASE WHEN (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') 
                              OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review')
                              OR d.iStatusId IN (20, 21))
                        THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)) ELSE 0 END), 0) AS PendingPages,

        -- Active Makers in Dept
        ISNULL((
            SELECT COUNT(*) 
            FROM [master].[User] u 
            WHERE u.iDepartmentId = dpt.iDepartmentId 
              AND u.bIsActive = 1 
              AND (u.iRoleId IN (7, 4) OR u.sUserName LIKE '%maker%')
        ), 0) AS ActiveMakers,

        -- Active Checkers in Dept
        ISNULL((
            SELECT COUNT(*) 
            FROM [master].[User] u 
            WHERE u.iDepartmentId = dpt.iDepartmentId 
              AND u.bIsActive = 1 
              AND (u.iRoleId IN (8, 5) OR u.sUserName LIKE '%checker%')
        ), 0) AS ActiveCheckers,

        -- Completion Rate
        CAST(
            CASE WHEN COUNT(d.iDocId) > 0 
                 THEN (CAST(COUNT(CASE WHEN (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review') 
                                             OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
                                       THEN 1 END) AS DECIMAL(10,2)) / COUNT(d.iDocId)) * 100.0
                 ELSE 0.0 END 
            AS DECIMAL(5, 2)
        ) AS CompletionRate

    FROM [master].[Department] dpt
    LEFT JOIN [master].[Zone] z ON dpt.iZoneId = z.iZoneId
    LEFT JOIN [dms].[Documents] d ON d.iDepartmentId = dpt.iDepartmentId 
                                  AND d.bIsActive = 1 
                                  AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
                                  AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
                                  AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
    LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
    WHERE (dpt.bIsActive = 1 OR dpt.bIsActive IS NULL)
      AND (@iZoneId IS NULL OR dpt.iZoneId = @iZoneId)
    GROUP BY dpt.iDepartmentId, dpt.sDepartmentName, z.sZoneName
    ORDER BY dpt.sDepartmentName ASC;
END;
GO

-- ============================================================================
-- 3. [dms].[sp_Reports_GetDailyIntakeVsRejection]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Reports_GetDailyIntakeVsRejection]
    @dtFromDate DATE = NULL,
    @dtToDate DATE = NULL,
    @iDepartmentId INT = NULL,
    @iZoneId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @dtFromDate IS NULL
        SET @dtFromDate = DATEADD(DAY, -30, CAST(SYSDATETIMEOFFSET() AS DATE));
    IF @dtToDate IS NULL
        SET @dtToDate = CAST(SYSDATETIMEOFFSET() AS DATE);

    ;WITH Dates AS (
        SELECT @dtFromDate AS [Date]
        UNION ALL
        SELECT DATEADD(DAY, 1, [Date])
        FROM Dates
        WHERE [Date] < @dtToDate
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
        CAST(
            CASE WHEN ISNULL(intake.IntakeFiles, 0) > 0
                 THEN (CAST(ISNULL(rej.RejectedFiles, 0) AS DECIMAL(10,2)) / intake.IntakeFiles) * 100.0
                 ELSE 0.0 END
            AS DECIMAL(5, 2)
        ) AS RejectionRate
    FROM Dates cal
    OUTER APPLY (
        SELECT 
            COUNT(*) AS IntakeFiles,
            ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS IntakePages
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
        FROM [dms].[AgencyCheckerReviews] r
        INNER JOIN [dms].[Documents] d ON r.iDocId = d.iDocId
        WHERE CAST(r.dtReviewedAt AS DATE) = cal.[Date]
          AND r.sDecision = 'approve'
          AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId)
          AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)
    ) appr
    OUTER APPLY (
        SELECT 
            COUNT(*) AS RejectedFiles,
            ISNULL(SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))), 0) AS RejectedPages
        FROM [dms].[AgencyCheckerReviews] r
        INNER JOIN [dms].[Documents] d ON r.iDocId = d.iDocId
        WHERE CAST(r.dtReviewedAt AS DATE) = cal.[Date]
          AND r.sDecision = 'reject'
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
          AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') 
               OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review')
               OR d.iStatusId IN (20, 21))
          AND d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
          AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId)
          AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)
    ) pend
    ORDER BY cal.[Date] DESC
    OPTION (MAXRECURSION 1000);
END;
GO
