-- ============================================================================
-- Nahar DMS: Fix [master].[sp_GetUsers] to return Role, Department & Company
-- Target Database: [Nahar-DMS]
-- ============================================================================
-- Issue:
--   In User Management table, ROLE, DEPARTMENT, and COMPANY NAME show "—"
--   when [master].[sp_GetUsers] does not LEFT JOIN [master].[Role],
--   [master].[Department], and [master].[Zone].
-- ============================================================================

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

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

    -- Action 1: Get single user for login or details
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
          AND (@iRoleId IS NOT NULL OR u.iRoleId <> 1) -- Hide Super Admin from Users Table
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
          AND (@iRoleId IS NOT NULL OR u.iRoleId <> 1) -- Hide Super Admin from Users Table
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
