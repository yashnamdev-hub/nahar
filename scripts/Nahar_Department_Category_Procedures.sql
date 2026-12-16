-- ============================================================================
-- Nahar-DMS: Stored Procedures for Department (Main Category) & Sub-Category CRUD
-- Run this script once in SSMS against [Nahar-DMS].
-- Procedures created/updated:
--   1. [master].[sp_Department_CRUD]
--   2. [master].[sp_Category_CRUD]
--   3. [master].[SP_Form_Data] (adds Department -> Category filtering & aliases)
-- ============================================================================

USE [Nahar-DMS];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. [master].[sp_Department_CRUD]
-- ============================================================================
CREATE OR ALTER PROCEDURE [master].[sp_Department_CRUD]
(
    @sAction          VARCHAR(30),
    @iDepartmentId    INT = NULL,
    @sDepartmentName  NVARCHAR(200) = NULL,
    @sDepartmentCode  NVARCHAR(50) = NULL,
    @iZoneId          INT = NULL,
    @bIsActive        BIT = 1,
    @bIncludeInactive BIT = 0,
    @iExcludeId       INT = NULL,
    @iUserId          INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @sAction = 'GetById'
    BEGIN
        SELECT
            d.[iDepartmentId] AS Id,
            d.[iZoneId] AS ZoneId,
            z.[sZoneName] AS ZoneName,
            d.[sDepartmentName] AS Name,
            d.[sDepartmentCode] AS Code,
            CAST(ISNULL(d.[bIsActive], 1) AS BIT) AS IsActive,
            d.[dtCreated] AS CreatedAt,
            d.[dtUpdated] AS UpdatedAt,
            ISNULL(catCounts.[CategoryCount], 0) AS CategoryCount,
            ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
        FROM [master].[Department] d
        LEFT JOIN [master].[Zone] z ON d.[iZoneId] = z.[iZoneId]
        OUTER APPLY (
            SELECT COUNT(*) AS [CategoryCount]
            FROM [master].[Category] c
            WHERE c.[iDepartmentId] = d.[iDepartmentId]
              AND ISNULL(c.[bIsActive], 1) = 1
        ) catCounts
        OUTER APPLY (
            SELECT COUNT(*) AS [DocumentCount]
            FROM [dms].[Documents] doc
            WHERE doc.[iDepartmentId] = d.[iDepartmentId]
              AND ISNULL(doc.[bIsActive], 1) = 1
              AND ISNULL(doc.[bIsDeleted], 0) = 0
        ) docCounts
        WHERE d.[iDepartmentId] = @iDepartmentId;
        RETURN;
    END

    IF @sAction = 'GetAll'
    BEGIN
        SELECT
            d.[iDepartmentId] AS Id,
            d.[iZoneId] AS ZoneId,
            z.[sZoneName] AS ZoneName,
            d.[sDepartmentName] AS Name,
            d.[sDepartmentCode] AS Code,
            CAST(ISNULL(d.[bIsActive], 1) AS BIT) AS IsActive,
            d.[dtCreated] AS CreatedAt,
            d.[dtUpdated] AS UpdatedAt,
            ISNULL(catCounts.[CategoryCount], 0) AS CategoryCount,
            ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
        FROM [master].[Department] d
        LEFT JOIN [master].[Zone] z ON d.[iZoneId] = z.[iZoneId]
        OUTER APPLY (
            SELECT COUNT(*) AS [CategoryCount]
            FROM [master].[Category] c
            WHERE c.[iDepartmentId] = d.[iDepartmentId]
              AND ISNULL(c.[bIsActive], 1) = 1
        ) catCounts
        OUTER APPLY (
            SELECT COUNT(*) AS [DocumentCount]
            FROM [dms].[Documents] doc
            WHERE doc.[iDepartmentId] = d.[iDepartmentId]
              AND ISNULL(doc.[bIsActive], 1) = 1
              AND ISNULL(doc.[bIsDeleted], 0) = 0
        ) docCounts
        WHERE (@bIncludeInactive = 1 OR ISNULL(d.[bIsActive], 1) = 1)
        ORDER BY d.[iDepartmentId] ASC;
        RETURN;
    END

    IF @sAction = 'ExistsByName'
    BEGIN
        SELECT COUNT(1)
        FROM [master].[Department]
        WHERE ISNULL([bIsActive], 1) = 1
          AND LOWER(LTRIM(RTRIM([sDepartmentName]))) = LOWER(LTRIM(RTRIM(@sDepartmentName)))
          AND (@iExcludeId IS NULL OR [iDepartmentId] <> @iExcludeId);
        RETURN;
    END

    IF @sAction = 'ExistsByCode'
    BEGIN
        SELECT COUNT(1)
        FROM [master].[Department]
        WHERE ISNULL([bIsActive], 1) = 1
          AND LOWER(LTRIM(RTRIM(ISNULL([sDepartmentCode], N'')))) = LOWER(LTRIM(RTRIM(@sDepartmentCode)))
          AND (@iExcludeId IS NULL OR [iDepartmentId] <> @iExcludeId);
        RETURN;
    END

    IF @sAction = 'Create'
    BEGIN
        DECLARE @ResolvedZoneId INT = CASE WHEN @iZoneId > 0 THEN @iZoneId ELSE NULL END;
        IF @ResolvedZoneId IS NULL
        BEGIN
            IF OBJECT_ID(N'[master].[Zone]', N'U') IS NOT NULL
                SELECT TOP (1) @ResolvedZoneId = [iZoneId] FROM [master].[Zone] ORDER BY [iZoneId];

            IF @ResolvedZoneId IS NULL
            BEGIN
                DECLARE @IsZoneNullable BIT = (
                    SELECT [is_nullable]
                    FROM sys.columns
                    WHERE [object_id] = OBJECT_ID(N'[master].[Department]')
                      AND [name] = N'iZoneId'
                );
                IF @IsZoneNullable = 0 SET @ResolvedZoneId = 1;
            END
        END

        DECLARE @ResolvedUserId INT = CASE WHEN @iUserId > 0 THEN @iUserId ELSE NULL END;
        IF @ResolvedUserId IS NULL
        BEGIN
            DECLARE @IsCreatedByNullable BIT = (
                SELECT [is_nullable]
                FROM sys.columns
                WHERE [object_id] = OBJECT_ID(N'[master].[Department]')
                  AND [name] = N'iCreatedBy'
            );
            IF @IsCreatedByNullable = 0 AND OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
                SELECT TOP (1) @ResolvedUserId = [iUserId] FROM [master].[User] ORDER BY [iUserId];
        END

        DECLARE @ResolvedCode NVARCHAR(50) = NULLIF(UPPER(LTRIM(RTRIM(@sDepartmentCode))), N'');
        IF @ResolvedCode IS NULL
        BEGIN
            DECLARE @NextNum INT = (SELECT ISNULL(MAX([iDepartmentId]), 0) + 1 FROM [master].[Department]);
            DECLARE @Attempt INT = 0;
            WHILE @Attempt < 25
            BEGIN
                DECLARE @NumStr NVARCHAR(20) = CAST(@NextNum + @Attempt AS NVARCHAR(20));
                DECLARE @Candidate NVARCHAR(50) = CASE
                    WHEN (@NextNum + @Attempt) < 10 THEN N'CAT-0' + @NumStr
                    ELSE N'CAT-' + @NumStr
                END;
                IF LEN(@Candidate) > 10 SET @Candidate = N'D' + @NumStr;

                IF NOT EXISTS (SELECT 1 FROM [master].[Department] WHERE [sDepartmentCode] = @Candidate)
                BEGIN
                    SET @ResolvedCode = @Candidate;
                    BREAK;
                END
                SET @Attempt += 1;
            END

            IF @ResolvedCode IS NULL
                SET @ResolvedCode = N'D' + RIGHT(CAST(DATEDIFF(SECOND, '2020-01-01', GETUTCDATE()) AS NVARCHAR(20)), 9);
        END

        INSERT INTO [master].[Department]
            ([iZoneId], [sDepartmentName], [sDepartmentCode], [bIsActive], [dtCreated], [dtUpdated], [iCreatedBy], [iUpdatedBy])
        VALUES
            (@ResolvedZoneId, LTRIM(RTRIM(@sDepartmentName)), @ResolvedCode, 1, SYSDATETIME(), SYSDATETIME(), @ResolvedUserId, @ResolvedUserId);

        SELECT CAST(SCOPE_IDENTITY() AS INT) AS DepartmentId;
        RETURN;
    END

    IF @sAction = 'Update'
    BEGIN
        DECLARE @UpdUserId INT = CASE WHEN @iUserId > 0 THEN @iUserId ELSE NULL END;

        UPDATE [master].[Department]
        SET [sDepartmentName] = LTRIM(RTRIM(@sDepartmentName)),
            [sDepartmentCode] = CASE
                WHEN @sDepartmentCode IS NULL OR LTRIM(RTRIM(@sDepartmentCode)) = N'' THEN [sDepartmentCode]
                ELSE UPPER(LTRIM(RTRIM(@sDepartmentCode)))
            END,
            [iZoneId]    = COALESCE(NULLIF(@iZoneId, 0), [iZoneId]),
            [bIsActive]  = ISNULL(@bIsActive, 1),
            [dtUpdated]  = SYSDATETIME(),
            [iUpdatedBy] = COALESCE(@UpdUserId, [iUpdatedBy])
        WHERE [iDepartmentId] = @iDepartmentId;

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END

    IF @sAction = 'Delete'
    BEGIN
        SET XACT_ABORT ON;

        IF NOT EXISTS (SELECT 1 FROM [master].[Department] WHERE [iDepartmentId] = @iDepartmentId)
        BEGIN
            SELECT CAST(0 AS BIT) AS Found, CAST(0 AS BIT) AS HardDeleted, 0 AS CategoriesAffected;
            RETURN;
        END

        DECLARE @DelUserId INT = CASE WHEN @iUserId > 0 THEN @iUserId ELSE NULL END;
        DECLARE @Refs INT = 0;

        IF OBJECT_ID(N'[dms].[Documents]', N'U') IS NOT NULL
        BEGIN
            SELECT @Refs += COUNT(1)
            FROM [dms].[Documents] d
            WHERE d.[iDepartmentId] = @iDepartmentId
               OR d.[iCategoryId] IN (SELECT [iCategoryId] FROM [master].[Category] WHERE [iDepartmentId] = @iDepartmentId);
        END

        IF OBJECT_ID(N'[dms].[DocumentIndex]', N'U') IS NOT NULL
        BEGIN
            SELECT @Refs += COUNT(1)
            FROM [dms].[DocumentIndex] idx
            WHERE idx.[iDepartmentId] = @iDepartmentId
               OR idx.[iCategoryId] IN (SELECT [iCategoryId] FROM [master].[Category] WHERE [iDepartmentId] = @iDepartmentId);
        END

        IF OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
            SELECT @Refs += COUNT(1) FROM [master].[User] WHERE [iDepartmentId] = @iDepartmentId;

        IF OBJECT_ID(N'[master].[DocumentCategoryMetadata]', N'U') IS NOT NULL
        BEGIN
            SELECT @Refs += COUNT(1)
            FROM [master].[DocumentCategoryMetadata]
            WHERE [iCategoryId] IN (SELECT [iCategoryId] FROM [master].[Category] WHERE [iDepartmentId] = @iDepartmentId);
        END

        IF OBJECT_ID(N'[dms].[RetentionPolicies]', N'U') IS NOT NULL
        BEGIN
            SELECT @Refs += COUNT(1)
            FROM [dms].[RetentionPolicies]
            WHERE [iCategoryId] IN (SELECT [iCategoryId] FROM [master].[Category] WHERE [iDepartmentId] = @iDepartmentId);
        END

        DECLARE @CatCount INT = 0;

        BEGIN TRANSACTION;

        IF @Refs = 0
        BEGIN
            SAVE TRANSACTION before_dept_hard_delete;
            BEGIN TRY
                DELETE FROM [master].[Category] WHERE [iDepartmentId] = @iDepartmentId;
                SET @CatCount = @@ROWCOUNT;

                DELETE FROM [master].[Department] WHERE [iDepartmentId] = @iDepartmentId;
                COMMIT TRANSACTION;

                SELECT CAST(1 AS BIT) AS Found, CAST(1 AS BIT) AS HardDeleted, @CatCount AS CategoriesAffected;
                RETURN;
            END TRY
            BEGIN CATCH
                IF XACT_STATE() = 1
                    ROLLBACK TRANSACTION before_dept_hard_delete;
            END CATCH
        END

        UPDATE [master].[Category]
        SET [bIsActive] = 0,
            [dtModifiedDate] = SYSDATETIME()
        WHERE [iDepartmentId] = @iDepartmentId
          AND ISNULL([bIsActive], 1) = 1;
        SET @CatCount = @@ROWCOUNT;

        UPDATE [master].[Department]
        SET [bIsActive] = 0,
            [dtUpdated] = SYSDATETIME(),
            [iUpdatedBy] = COALESCE(@DelUserId, [iUpdatedBy])
        WHERE [iDepartmentId] = @iDepartmentId;

        COMMIT TRANSACTION;

        SELECT CAST(1 AS BIT) AS Found, CAST(0 AS BIT) AS HardDeleted, @CatCount AS CategoriesAffected;
        RETURN;
    END
END;
GO

-- ============================================================================
-- 2. [master].[sp_Category_CRUD]
-- ============================================================================
CREATE OR ALTER PROCEDURE [master].[sp_Category_CRUD]
(
    @sAction          VARCHAR(30),
    @iCategoryId      INT = NULL,
    @sCategoryName    NVARCHAR(200) = NULL,
    @sDescription     NVARCHAR(MAX) = NULL,
    @iDepartmentId    INT = NULL,
    @bIsActive        BIT = 1,
    @bIncludeInactive BIT = 0,
    @iExcludeId       INT = NULL,
    @Limit            INT = 50,
    @Offset           INT = 0
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @sAction = 'GetById'
    BEGIN
        SELECT
            c.[iCategoryId] AS Id,
            c.[sCategoryName] AS Name,
            c.[sDescription] AS Description,
            CAST(ISNULL(c.[bIsActive], 1) AS BIT) AS IsActive,
            c.[dtCreatedDate] AS CreatedAt,
            c.[dtModifiedDate] AS UpdatedAt,
            c.[iDepartmentId] AS DepartmentId,
            d.[sDepartmentName] AS DepartmentName
        FROM [master].[Category] c
        LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
        WHERE c.[iCategoryId] = @iCategoryId;
        RETURN;
    END

    IF @sAction = 'GetAllActive'
    BEGIN
        SELECT
            c.[iCategoryId] AS Id,
            c.[sCategoryName] AS Name,
            c.[sDescription] AS Description,
            CAST(ISNULL(c.[bIsActive], 1) AS BIT) AS IsActive,
            c.[dtCreatedDate] AS CreatedAt,
            c.[dtModifiedDate] AS UpdatedAt,
            c.[iDepartmentId] AS DepartmentId,
            d.[sDepartmentName] AS DepartmentName
        FROM [master].[Category] c
        LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
        WHERE ISNULL(c.[bIsActive], 1) = 1
          AND (c.[iDepartmentId] IS NULL OR ISNULL(d.[bIsActive], 1) = 1)
        ORDER BY c.[iDepartmentId] ASC, c.[iCategoryId] ASC;
        RETURN;
    END

    IF @sAction = 'GetCount'
    BEGIN
        SELECT COUNT_BIG(1) FROM [master].[Category];
        RETURN;
    END

    IF @sAction = 'GetPaged'
    BEGIN
        SELECT
            c.[iCategoryId] AS Id,
            c.[sCategoryName] AS Name,
            c.[sDescription] AS Description,
            CAST(ISNULL(c.[bIsActive], 1) AS BIT) AS IsActive,
            c.[dtCreatedDate] AS CreatedAt,
            c.[dtModifiedDate] AS UpdatedAt,
            c.[iDepartmentId] AS DepartmentId,
            d.[sDepartmentName] AS DepartmentName
        FROM [master].[Category] c
        LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
        ORDER BY c.[iDepartmentId] ASC, c.[iCategoryId] ASC
        OFFSET @Offset ROWS FETCH NEXT @Limit ROWS ONLY;
        RETURN;
    END

    IF @sAction = 'GetAllWithDocumentCount'
    BEGIN
        SELECT
            c.[iCategoryId] AS Id,
            c.[sCategoryName] AS Name,
            c.[sDescription] AS Description,
            CAST(ISNULL(c.[bIsActive], 1) AS BIT) AS IsActive,
            c.[dtCreatedDate] AS CreatedAt,
            c.[dtModifiedDate] AS UpdatedAt,
            c.[iDepartmentId] AS DepartmentId,
            d.[sDepartmentName] AS DepartmentName,
            ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
        FROM [master].[Category] c
        LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
        OUTER APPLY (
            SELECT COUNT(*) AS [DocumentCount]
            FROM [dms].[Documents] doc
            WHERE doc.[iCategoryId] = c.[iCategoryId]
              AND ISNULL(doc.[bIsActive], 1) = 1
              AND ISNULL(doc.[bIsDeleted], 0) = 0
        ) docCounts
        WHERE (@bIncludeInactive = 1 OR (ISNULL(c.[bIsActive], 1) = 1 AND (c.[iDepartmentId] IS NULL OR ISNULL(d.[bIsActive], 1) = 1)))
          AND (@iDepartmentId IS NULL OR c.[iDepartmentId] = @iDepartmentId)
        ORDER BY c.[iDepartmentId] ASC, c.[iCategoryId] ASC;
        RETURN;
    END

    IF @sAction = 'ExistsByName'
    BEGIN
        SELECT COUNT(1)
        FROM [master].[Category]
        WHERE ISNULL([bIsActive], 1) = 1
          AND LOWER(LTRIM(RTRIM([sCategoryName]))) = LOWER(LTRIM(RTRIM(@sCategoryName)))
          AND ((@iDepartmentId IS NULL AND [iDepartmentId] IS NULL) OR [iDepartmentId] = @iDepartmentId)
          AND (@iExcludeId IS NULL OR [iCategoryId] <> @iExcludeId);
        RETURN;
    END

    IF @sAction = 'Create'
    BEGIN
        INSERT INTO [master].[Category]
            ([sCategoryName], [sDescription], [bIsActive], [dtCreatedDate], [dtModifiedDate], [iDepartmentId])
        VALUES
            (LTRIM(RTRIM(@sCategoryName)), NULLIF(LTRIM(RTRIM(@sDescription)), N''), 1, SYSDATETIME(), SYSDATETIME(), NULLIF(@iDepartmentId, 0));

        SELECT CAST(SCOPE_IDENTITY() AS INT) AS CategoryId;
        RETURN;
    END

    IF @sAction = 'Update'
    BEGIN
        UPDATE [master].[Category]
        SET [sCategoryName]  = LTRIM(RTRIM(@sCategoryName)),
            [sDescription]   = NULLIF(LTRIM(RTRIM(@sDescription)), N''),
            [bIsActive]      = ISNULL(@bIsActive, 1),
            [dtModifiedDate] = SYSDATETIME(),
            [iDepartmentId]  = COALESCE(NULLIF(@iDepartmentId, 0), [iDepartmentId])
        WHERE [iCategoryId] = @iCategoryId;

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END

    IF @sAction = 'Delete'
    BEGIN
        DECLARE @CatRefs INT = 0;

        IF OBJECT_ID(N'[dms].[Documents]', N'U') IS NOT NULL
            SELECT @CatRefs += COUNT(1) FROM [dms].[Documents] WHERE [iCategoryId] = @iCategoryId;

        IF OBJECT_ID(N'[dms].[DocumentIndex]', N'U') IS NOT NULL
            SELECT @CatRefs += COUNT(1) FROM [dms].[DocumentIndex] WHERE [iCategoryId] = @iCategoryId;

        IF OBJECT_ID(N'[master].[DocumentCategoryMetadata]', N'U') IS NOT NULL
            SELECT @CatRefs += COUNT(1) FROM [master].[DocumentCategoryMetadata] WHERE [iCategoryId] = @iCategoryId;

        IF OBJECT_ID(N'[dms].[RetentionPolicies]', N'U') IS NOT NULL
            SELECT @CatRefs += COUNT(1) FROM [dms].[RetentionPolicies] WHERE [iCategoryId] = @iCategoryId;

        IF @CatRefs = 0
        BEGIN
            BEGIN TRY
                DELETE FROM [master].[Category] WHERE [iCategoryId] = @iCategoryId;
                SELECT @@ROWCOUNT AS RowsAffected;
                RETURN;
            END TRY
            BEGIN CATCH
                -- Fallback to soft deactivation if another table references this category
            END CATCH
        END

        UPDATE [master].[Category]
        SET [bIsActive] = 0,
            [dtModifiedDate] = SYSDATETIME()
        WHERE [iCategoryId] = @iCategoryId;

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END
END;
GO

-- ============================================================================
-- 3. [master].[SP_Form_Data] (Department-filtered Category lookup)
-- ============================================================================
CREATE OR ALTER PROCEDURE [master].[SP_Form_Data]
(
    @sMode VARCHAR(50),
    @iId   INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @sMode IN ('Category', 'getCategories', 'Categories')
    BEGIN
        SELECT c.[iCategoryId], c.[sCategoryName], c.[iDepartmentId]
        FROM [master].[Category] c
        LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
        WHERE ISNULL(c.[bIsActive], 1) = 1
          AND (c.[iDepartmentId] IS NULL OR ISNULL(d.[bIsActive], 1) = 1)
          AND (@iId IS NULL OR c.[iDepartmentId] = @iId)
        ORDER BY c.[iDepartmentId] ASC, c.[iCategoryId] ASC;
    END
    ELSE IF @sMode = 'FileType'
    BEGIN
        SELECT iFileTypeId, sFileType
        FROM master.FileType
        WHERE bIsActive = 1
        ORDER BY iFileTypeId;
    END
    ELSE IF @sMode = 'Status'
    BEGIN
        SELECT iStatusId, sStatus
        FROM master.Status
        WHERE bIsActive = 1
        ORDER BY iStatusId;
    END
    ELSE IF @sMode = 'getRoles'
    BEGIN
        SELECT iRoleId, sRoleName
        FROM [master].[Role]
        WHERE bIsActive = 1
        ORDER BY iRoleId;
    END
    ELSE IF @sMode IN ('getDepartments', 'Department', 'Departments')
    BEGIN
        SELECT [iDepartmentId], [sDepartmentName], [iZoneId]
        FROM [master].[Department]
        WHERE ISNULL([bIsActive], 1) = 1
          AND (@iId IS NULL OR [iZoneId] = @iId)
        ORDER BY [iDepartmentId] ASC;
    END
    ELSE IF @sMode = 'getZones'
    BEGIN
        SELECT iZoneId, sZoneName
        FROM [master].[Zone]
        WHERE bIsActive = 1
        ORDER BY iZoneId;
    END
    ELSE IF @sMode = 'getWards'
    BEGIN
        SELECT iWardId, sWardName, iZoneId
        FROM [master].[Ward]
        WHERE bIsActive = 1
          AND (@iId IS NULL OR iZoneId = @iId)
        ORDER BY iWardNumber, sWardName;
    END
END;
GO
