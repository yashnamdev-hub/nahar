-- ============================================================================
-- Migration: V067__fix_sp_getusers_joins_and_scanned_by_page_counts.sql
-- Description:
--   1. [master].[sp_GetUsers] (User Management list & profile):
--      - Performs LEFT JOINs to [master].[Role], [master].[Department], [master].[Zone]
--      - Returns sRoleName, sDepartmentName, sZoneName so User Management table
--        displays actual Role, Department, and Zone instead of dashes ("—").
--      - Preserves exclusion of Super Admin (iRoleId = 1) from the general management list.
--
--   2. [dms].[sp_Reports_GetScannedByStats] (Scanned By Statistics Report):
--      - Adds TotalPagesScanned (Resultset 1: byScanner)
--      - Adds PagesScanned (Resultset 2: byDateAndScanner)
--      - Computes pages using SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1)))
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
-- 1. [master].[sp_GetUsers] - Fix Missing Role, Department, Zone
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
            u.iUserId,
            u.sUserName,
            u.sEmail,
            u.sPhone,
            u.sWhatsappNumber,
            u.sPasswordHash,
            u.sPasswordSalt,
            u.iRoleId,
            r.sRoleName,
            u.iDepartmentId,
            d.sDepartmentName,
            u.iZoneId,
            z.sZoneName,
            u.sFullName,
            u.sAvatarUrl,
            u.sLanguagePreference,
            u.bIsActive,
            u.bIsLocked,
            u.dtLockedUntil,
            u.iFailedLoginAttempts,
            u.dtPasswordExpiresAt,
            u.dtLastLogin
        FROM [master].[User] u WITH (NOLOCK)
        LEFT JOIN [master].[Role] r WITH (NOLOCK) ON u.iRoleId = r.iRoleId
        LEFT JOIN [master].[Department] d WITH (NOLOCK) ON u.iDepartmentId = d.iDepartmentId
        LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON u.iZoneId = z.iZoneId
        WHERE
            (@iId IS NOT NULL AND u.iUserId = @iId)
            OR
            (@sUserName IS NOT NULL AND (u.sUserName = @sUserName OR u.sEmail = @sUserName));
    END

    -- Action 2: Paged count for User Management table
    ELSE IF @sAction = 'userCountPaged'
    BEGIN
        SELECT COUNT(*) AS iTotalCount
        FROM [master].[User] u WITH (NOLOCK)
        LEFT JOIN [master].[Role] r WITH (NOLOCK) ON u.iRoleId = r.iRoleId
        LEFT JOIN [master].[Department] d WITH (NOLOCK) ON u.iDepartmentId = d.iDepartmentId
        LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON u.iZoneId = z.iZoneId
        WHERE (@izoneId IS NULL OR u.iZoneId = @izoneId)
          AND (@iDepartmentId IS NULL OR u.iDepartmentId = @iDepartmentId)
          AND (@iRoleId IS NULL OR u.iRoleId = @iRoleId)
          AND (@bIsActive IS NULL OR u.bIsActive = @bIsActive)
          AND (@iRoleId IS NOT NULL OR u.iRoleId <> 1) -- Hide Super Admin from Users Table!
          AND (@sSearchText IS NULL
               OR u.sUserName LIKE '%' + @sSearchText + '%'
               OR u.sFullName LIKE '%' + @sSearchText + '%'
               OR u.sEmail LIKE '%' + @sSearchText + '%'
               OR r.sRoleName LIKE '%' + @sSearchText + '%'
               OR d.sDepartmentName LIKE '%' + @sSearchText + '%'
               OR z.sZoneName LIKE '%' + @sSearchText + '%');
    END

    -- Action 3: Paged user records for User Management table
    ELSE IF @sAction = 'userGetPaged'
    BEGIN
        SELECT
            u.iUserId,
            u.sUserName,
            u.sEmail,
            u.sPhone,
            u.sWhatsappNumber,
            u.iRoleId,
            r.sRoleName,
            u.iDepartmentId,
            d.sDepartmentName,
            u.iZoneId,
            z.sZoneName,
            u.sFullName,
            u.sAvatarUrl,
            u.sLanguagePreference,
            u.bIsActive,
            u.bIsLocked,
            u.dtLockedUntil,
            u.iFailedLoginAttempts,
            u.dtPasswordExpiresAt,
            u.dtLastLogin
        FROM [master].[User] u WITH (NOLOCK)
        LEFT JOIN [master].[Role] r WITH (NOLOCK) ON u.iRoleId = r.iRoleId
        LEFT JOIN [master].[Department] d WITH (NOLOCK) ON u.iDepartmentId = d.iDepartmentId
        LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON u.iZoneId = z.iZoneId
        WHERE (@izoneId IS NULL OR u.iZoneId = @izoneId)
          AND (@iDepartmentId IS NULL OR u.iDepartmentId = @iDepartmentId)
          AND (@iRoleId IS NULL OR u.iRoleId = @iRoleId)
          AND (@bIsActive IS NULL OR u.bIsActive = @bIsActive)
          AND (@iRoleId IS NOT NULL OR u.iRoleId <> 1) -- Hide Super Admin from Users Table!
          AND (@sSearchText IS NULL
               OR u.sFullName LIKE '%' + @sSearchText + '%'
               OR u.sUserName LIKE '%' + @sSearchText + '%'
               OR u.sEmail LIKE '%' + @sSearchText + '%'
               OR r.sRoleName LIKE '%' + @sSearchText + '%'
               OR d.sDepartmentName LIKE '%' + @sSearchText + '%'
               OR z.sZoneName LIKE '%' + @sSearchText + '%')
        ORDER BY u.sFullName
        OFFSET ISNULL(@Offset, 0) ROWS
        FETCH NEXT ISNULL(@Limit, 50) ROWS ONLY;
    END
END;
GO

-- ============================================================================
-- 2. [dms].[sp_Reports_GetScannedByStats] - Add TotalPagesScanned & PagesScanned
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

    -- Pre-aggregate document pages per index entry to avoid multiplication on multiple revisions
    ;WITH DocPageSums AS (
        SELECT
            d.iDocIndexId,
            SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) AS TotalDocPages
        FROM [dms].[Documents] d WITH (NOLOCK)
        WHERE d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        GROUP BY d.iDocIndexId
    ),
    Filtered AS (
        SELECT
            COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') AS ScanBy,
            CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) AS ScanDate,
            ISNULL(dp.TotalDocPages, 1) AS PageCount
        FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
        LEFT JOIN DocPageSums dp ON dp.iDocIndexId = idx.iDocIndexId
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
            SUM(ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))) AS TotalDocPages
        FROM [dms].[Documents] d WITH (NOLOCK)
        WHERE d.bIsActive = 1 AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        GROUP BY d.iDocIndexId
    ),
    Filtered AS (
        SELECT
            COALESCE(NULLIF(LTRIM(RTRIM(idx.[sScanBy])), N''), N'Not Specified') AS ScanBy,
            CAST(COALESCE(idx.[dtScanDate], idx.[dtDocReceivedDate], idx.[dtCreatedDate]) AS DATE) AS ScanDate,
            ISNULL(dp.TotalDocPages, 1) AS PageCount
        FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
        LEFT JOIN DocPageSums dp ON dp.iDocIndexId = idx.iDocIndexId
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
