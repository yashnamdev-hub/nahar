USE [MunicipalCorporationLudhianaDB]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

-- ============================================================================
-- Migration: V050__update_user_productivity_sp_user_scoping.sql
-- Description: Adds @iUserId parameter to [dms].[sp_Admin_GetUserProductivityReport]
--              to allow user-specific report scoping (for Makers & Checkers).
-- ============================================================================

CREATE OR ALTER PROCEDURE [dms].[sp_Admin_GetUserProductivityReport]
    @dtFromDate DATE = NULL,
    @dtToDate DATE = NULL,
    @iUserId INT = NULL,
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

        -- 10. Checker reviewed files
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
    ORDER BY u.sFullName ASC;
END;
GO
