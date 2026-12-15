-- ============================================================================
-- Migration: V064__exclude_super_admin_from_reports_and_user_list.sql
-- Description:
--   Excludes Super Admin (iRoleId = 1) from general user directories:
--   1. [dms].[sp_Admin_GetUserProductivityReport] (Reports -> User Productivity)
--   2. [master].[sp_GetUsers] (User Management list: userCountPaged & userGetPaged)
--   Note: Login and profile fetching by ID/username remain 100% active.
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. Exclude Super Admin from Reports: [dms].[sp_Admin_GetUserProductivityReport]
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
      AND (@iRoleId IS NOT NULL OR u.iRoleId <> 1) -- Hide Super Admin (iRoleId = 1) from Productivity Report!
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
-- 2. Exclude Super Admin from Users List: [master].[sp_GetUsers]
-- ============================================================================
CREATE OR ALTER PROCEDURE [master].[sp_GetUsers]
(
    @sAction        VARCHAR(50),
    @iId            INT = NULL,
    @sUserName      NVARCHAR(100) = NULL,
    @izoneId        INT = NULL,
    @iDepartmentId  INT = NULL,
    @iRoleId        INT = NULL,
    @bIsActive      BIT = NULL,
    @sSearchText    VARCHAR(50) = NULL,
    @Offset         INT = NULL,
    @Limit          INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Action 1: Get single user for login or details (Super Admin can still log in normally!)
    IF @sAction = 'getUsers'
    BEGIN
        SELECT
            iUserId,
            sUserName,
            sEmail,
            sPhone,
            sWhatsappNumber,
            sPasswordHash,
            sPasswordSalt,
            iRoleId,
            iDepartmentId,
            iZoneId,
            sFullName,
            sAvatarUrl,
            sLanguagePreference,
            bIsActive,
            bIsLocked,
            dtLockedUntil,
            iFailedLoginAttempts,
            dtPasswordExpiresAt,
            dtLastLogin
        FROM [master].[User]
        WHERE
            (@iId IS NOT NULL AND iUserId = @iId)
            OR
            (@sUserName IS NOT NULL AND (sUserName = @sUserName OR sEmail = @sUserName));
    END

    -- Action 2: Paged count for User Management table
    ELSE IF @sAction = 'userCountPaged'
    BEGIN
        SELECT COUNT(*) AS iTotalCount
        FROM [master].[User]
        WHERE (@izoneId IS NULL OR iZoneId = @izoneId)
          AND (@iDepartmentId IS NULL OR iDepartmentId = @iDepartmentId)
          AND (@iRoleId IS NULL OR iRoleId = @iRoleId)
          AND (@bIsActive IS NULL OR bIsActive = @bIsActive)
          AND (@iRoleId IS NOT NULL OR iRoleId <> 1) -- Hide Super Admin from Users Table!
          AND (@sSearchText IS NULL
               OR sUserName LIKE '%' + @sSearchText + '%'
               OR sFullName LIKE '%' + @sSearchText + '%'
               OR sEmail LIKE '%' + @sSearchText + '%');
    END

    -- Action 3: Paged user records for User Management table
    ELSE IF @sAction = 'userGetPaged'
    BEGIN
        SELECT
            iUserId,
            sUserName,
            sEmail,
            sPhone,
            sWhatsappNumber,
            iRoleId,
            iDepartmentId,
            iZoneId,
            sFullName,
            sAvatarUrl,
            sLanguagePreference,
            bIsActive,
            bIsLocked,
            dtLockedUntil,
            iFailedLoginAttempts,
            dtPasswordExpiresAt,
            dtLastLogin
        FROM [master].[User]
        WHERE (@izoneId IS NULL OR iZoneId = @izoneId)
          AND (@iDepartmentId IS NULL OR iDepartmentId = @iDepartmentId)
          AND (@iRoleId IS NULL OR iRoleId = @iRoleId)
          AND (@bIsActive IS NULL OR bIsActive = @bIsActive)
          AND (@iRoleId IS NOT NULL OR iRoleId <> 1) -- Hide Super Admin from Users Table!
          AND (@sSearchText IS NULL
               OR sFullName LIKE '%' + @sSearchText + '%'
               OR sUserName LIKE '%' + @sSearchText + '%'
               OR sEmail LIKE '%' + @sSearchText + '%')
        ORDER BY sFullName
        OFFSET ISNULL(@Offset, 0) ROWS
        FETCH NEXT ISNULL(@Limit, 50) ROWS ONLY;
    END
END;
GO
