-- ============================================================================
-- Nahar-DMS: Stored Procedures for Zone & Block (Ward) CRUD
-- Run this script once in SSMS against [Nahar-DMS].
-- Procedures created/updated:
--   1. [master].[sp_Zone_CRUD]
--   2. [master].[sp_Ward_CRUD]
-- ============================================================================

USE [Nahar-DMS];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. [master].[sp_Zone_CRUD]
-- ============================================================================
CREATE OR ALTER PROCEDURE [master].[sp_Zone_CRUD]
(
    @sAction          VARCHAR(30),
    @iZoneId          INT = NULL,
    @sZoneName        NVARCHAR(200) = NULL,
    @sZoneCode        NVARCHAR(50) = NULL,
    @bIsActive        BIT = 1,
    @bIncludeInactive BIT = 0,
    @iExcludeId       INT = NULL,
    @iUserId          INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @HasZoneCode BIT = CASE WHEN COL_LENGTH(N'[master].[Zone]', N'sZoneCode') IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @CreatedCol  SYSNAME = CASE
        WHEN COL_LENGTH(N'[master].[Zone]', N'dtCreated') IS NOT NULL THEN N'dtCreated'
        WHEN COL_LENGTH(N'[master].[Zone]', N'dtCreatedDate') IS NOT NULL THEN N'dtCreatedDate'
        ELSE NULL END;
    DECLARE @UpdatedCol  SYSNAME = CASE
        WHEN COL_LENGTH(N'[master].[Zone]', N'dtUpdated') IS NOT NULL THEN N'dtUpdated'
        WHEN COL_LENGTH(N'[master].[Zone]', N'dtModifiedDate') IS NOT NULL THEN N'dtModifiedDate'
        ELSE NULL END;

    DECLARE @CodeExpr    NVARCHAR(100) = CASE WHEN @HasZoneCode = 1 THEN N'z.[sZoneCode]' ELSE N'CAST(NULL AS NVARCHAR(50))' END;
    DECLARE @CreatedExpr NVARCHAR(100) = CASE WHEN @CreatedCol IS NOT NULL THEN N'z.' + QUOTENAME(@CreatedCol) ELSE N'CAST(NULL AS DATETIME2)' END;
    DECLARE @UpdatedExpr NVARCHAR(100) = CASE WHEN @UpdatedCol IS NOT NULL THEN N'z.' + QUOTENAME(@UpdatedCol) ELSE N'CAST(NULL AS DATETIME2)' END;
    DECLARE @Sql         NVARCHAR(MAX);

    IF @sAction = 'GetById'
    BEGIN
        SET @Sql = N'
            SELECT
                z.[iZoneId] AS Id,
                z.[sZoneName] AS Name,
                ' + @CodeExpr + N' AS Code,
                CAST(ISNULL(z.[bIsActive], 1) AS BIT) AS IsActive,
                ' + @CreatedExpr + N' AS CreatedAt,
                ' + @UpdatedExpr + N' AS UpdatedAt,
                ISNULL(wCounts.[WardCount], 0) AS WardCount,
                ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
            FROM [master].[Zone] z
            OUTER APPLY (
                SELECT COUNT(*) AS [WardCount]
                FROM [master].[Ward] w
                WHERE w.[iZoneId] = z.[iZoneId]
                  AND ISNULL(w.[bIsActive], 1) = 1
            ) wCounts
            OUTER APPLY (
                SELECT COUNT(*) AS [DocumentCount]
                FROM [dms].[Documents] doc
                WHERE doc.[iZoneId] = z.[iZoneId]
                  AND ISNULL(doc.[bIsActive], 1) = 1
                  AND ISNULL(doc.[bIsDeleted], 0) = 0
            ) docCounts
            WHERE z.[iZoneId] = @pZoneId;';

        EXEC sp_executesql @Sql, N'@pZoneId INT', @pZoneId = @iZoneId;
        RETURN;
    END

    IF @sAction = 'GetAll'
    BEGIN
        SET @Sql = N'
            SELECT
                z.[iZoneId] AS Id,
                z.[sZoneName] AS Name,
                ' + @CodeExpr + N' AS Code,
                CAST(ISNULL(z.[bIsActive], 1) AS BIT) AS IsActive,
                ' + @CreatedExpr + N' AS CreatedAt,
                ' + @UpdatedExpr + N' AS UpdatedAt,
                ISNULL(wCounts.[WardCount], 0) AS WardCount,
                ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
            FROM [master].[Zone] z
            OUTER APPLY (
                SELECT COUNT(*) AS [WardCount]
                FROM [master].[Ward] w
                WHERE w.[iZoneId] = z.[iZoneId]
                  AND ISNULL(w.[bIsActive], 1) = 1
            ) wCounts
            OUTER APPLY (
                SELECT COUNT(*) AS [DocumentCount]
                FROM [dms].[Documents] doc
                WHERE doc.[iZoneId] = z.[iZoneId]
                  AND ISNULL(doc.[bIsActive], 1) = 1
                  AND ISNULL(doc.[bIsDeleted], 0) = 0
            ) docCounts
            WHERE (@pIncludeInactive = 1 OR ISNULL(z.[bIsActive], 1) = 1)
            ORDER BY z.[iZoneId] ASC;';

        EXEC sp_executesql @Sql, N'@pIncludeInactive BIT', @pIncludeInactive = @bIncludeInactive;
        RETURN;
    END

    IF @sAction = 'ExistsByName'
    BEGIN
        SELECT COUNT(1)
        FROM [master].[Zone]
        WHERE ISNULL([bIsActive], 1) = 1
          AND LOWER(LTRIM(RTRIM([sZoneName]))) = LOWER(LTRIM(RTRIM(@sZoneName)))
          AND (@iExcludeId IS NULL OR [iZoneId] <> @iExcludeId);
        RETURN;
    END

    IF @sAction = 'ExistsByCode'
    BEGIN
        IF @HasZoneCode = 0
        BEGIN
            SELECT 0;
            RETURN;
        END

        SET @Sql = N'
            SELECT COUNT(1)
            FROM [master].[Zone]
            WHERE ISNULL([bIsActive], 1) = 1
              AND LOWER(LTRIM(RTRIM(ISNULL([sZoneCode], N'''')))) = LOWER(LTRIM(RTRIM(@pCode)))
              AND (@pExcludeId IS NULL OR [iZoneId] <> @pExcludeId);';

        EXEC sp_executesql @Sql,
            N'@pCode NVARCHAR(50), @pExcludeId INT',
            @pCode = @sZoneCode, @pExcludeId = @iExcludeId;
        RETURN;
    END

    IF @sAction = 'Create'
    BEGIN
        DECLARE @ResolvedCode NVARCHAR(50) = NULLIF(UPPER(LTRIM(RTRIM(@sZoneCode))), N'');
        IF @HasZoneCode = 1 AND @ResolvedCode IS NULL
        BEGIN
            DECLARE @NextZoneNum INT = (SELECT ISNULL(MAX([iZoneId]), 0) + 1 FROM [master].[Zone]);
            SET @ResolvedCode = CASE
                WHEN @NextZoneNum < 10 THEN N'ZN-0' + CAST(@NextZoneNum AS NVARCHAR(20))
                ELSE N'ZN-' + CAST(@NextZoneNum AS NVARCHAR(20))
            END;
            IF LEN(@ResolvedCode) > 10 SET @ResolvedCode = N'Z' + CAST(@NextZoneNum AS NVARCHAR(20));
        END

        DECLARE @Cols NVARCHAR(MAX) = N'[sZoneName], [bIsActive]';
        DECLARE @Vals NVARCHAR(MAX) = N'LTRIM(RTRIM(@pName)), 1';

        IF @HasZoneCode = 1
        BEGIN
            SET @Cols += N', [sZoneCode]';
            SET @Vals += N', @pCode';
        END
        IF @CreatedCol IS NOT NULL
        BEGIN
            SET @Cols += N', ' + QUOTENAME(@CreatedCol);
            SET @Vals += N', SYSDATETIME()';
        END
        IF @UpdatedCol IS NOT NULL
        BEGIN
            SET @Cols += N', ' + QUOTENAME(@UpdatedCol);
            SET @Vals += N', SYSDATETIME()';
        END
        IF COL_LENGTH(N'[master].[Zone]', N'iCreatedBy') IS NOT NULL
        BEGIN
            SET @Cols += N', [iCreatedBy]';
            SET @Vals += N', @pUserId';
        END
        IF COL_LENGTH(N'[master].[Zone]', N'iUpdatedBy') IS NOT NULL
        BEGIN
            SET @Cols += N', [iUpdatedBy]';
            SET @Vals += N', @pUserId';
        END

        DECLARE @ValidUserId INT = CASE WHEN @iUserId > 0 THEN @iUserId ELSE NULL END;
        IF @ValidUserId IS NULL AND OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
        BEGIN
            DECLARE @IsZoneCreatedByNullable BIT = (
                SELECT [is_nullable] FROM sys.columns
                WHERE [object_id] = OBJECT_ID(N'[master].[Zone]') AND [name] = N'iCreatedBy'
            );
            IF @IsZoneCreatedByNullable = 0
                SELECT TOP (1) @ValidUserId = [iUserId] FROM [master].[User] ORDER BY [iUserId];
        END

        SET @Sql = N'INSERT INTO [master].[Zone] (' + @Cols + N') VALUES (' + @Vals + N'); SELECT CAST(SCOPE_IDENTITY() AS INT) AS ZoneId;';
        EXEC sp_executesql @Sql,
            N'@pName NVARCHAR(200), @pCode NVARCHAR(50), @pUserId INT',
            @pName = @sZoneName, @pCode = @ResolvedCode, @pUserId = @ValidUserId;
        RETURN;
    END

    IF @sAction = 'Update'
    BEGIN
        DECLARE @SetClause NVARCHAR(MAX) = N'[sZoneName] = LTRIM(RTRIM(@pName)), [bIsActive] = ISNULL(@pIsActive, 1)';
        IF @HasZoneCode = 1
            SET @SetClause += N', [sZoneCode] = CASE WHEN @pCode IS NULL OR LTRIM(RTRIM(@pCode)) = N'''' THEN [sZoneCode] ELSE UPPER(LTRIM(RTRIM(@pCode))) END';
        IF @UpdatedCol IS NOT NULL
            SET @SetClause += N', ' + QUOTENAME(@UpdatedCol) + N' = SYSDATETIME()';
        IF COL_LENGTH(N'[master].[Zone]', N'iUpdatedBy') IS NOT NULL
            SET @SetClause += N', [iUpdatedBy] = COALESCE(@pUserId, [iUpdatedBy])';

        DECLARE @UpdUserId INT = CASE WHEN @iUserId > 0 THEN @iUserId ELSE NULL END;
        SET @Sql = N'UPDATE [master].[Zone] SET ' + @SetClause + N' WHERE [iZoneId] = @pZoneId; SELECT @@ROWCOUNT AS RowsAffected;';
        EXEC sp_executesql @Sql,
            N'@pZoneId INT, @pName NVARCHAR(200), @pCode NVARCHAR(50), @pIsActive BIT, @pUserId INT',
            @pZoneId = @iZoneId, @pName = @sZoneName, @pCode = @sZoneCode, @pIsActive = @bIsActive, @pUserId = @UpdUserId;
        RETURN;
    END

    IF @sAction = 'Delete'
    BEGIN
        SET XACT_ABORT ON;

        IF NOT EXISTS (SELECT 1 FROM [master].[Zone] WHERE [iZoneId] = @iZoneId)
        BEGIN
            SELECT CAST(0 AS BIT) AS Found, CAST(0 AS BIT) AS HardDeleted, 0 AS WardsAffected;
            RETURN;
        END

        DECLARE @Refs INT = 0;

        IF OBJECT_ID(N'[dms].[Documents]', N'U') IS NOT NULL
        BEGIN
            SELECT @Refs += COUNT(1)
            FROM [dms].[Documents] d
            WHERE d.[iZoneId] = @iZoneId;
        END

        IF OBJECT_ID(N'[dms].[DocumentIndex]', N'U') IS NOT NULL
        BEGIN
            SELECT @Refs += COUNT(1)
            FROM [dms].[DocumentIndex] idx
            WHERE idx.[iZoneId] = @iZoneId;
        END

        IF OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
            SELECT @Refs += COUNT(1) FROM [master].[User] WHERE [iZoneId] = @iZoneId;

        IF OBJECT_ID(N'[master].[Department]', N'U') IS NOT NULL
            SELECT @Refs += COUNT(1) FROM [master].[Department] WHERE [iZoneId] = @iZoneId;

        BEGIN TRANSACTION;

        IF @Refs = 0
        BEGIN
            SAVE TRANSACTION before_zone_hard_delete;
            BEGIN TRY
                DELETE FROM [master].[Zone] WHERE [iZoneId] = @iZoneId;
                COMMIT TRANSACTION;

                SELECT CAST(1 AS BIT) AS Found, CAST(1 AS BIT) AS HardDeleted, 0 AS WardsAffected;
                RETURN;
            END TRY
            BEGIN CATCH
                IF XACT_STATE() = 1
                    ROLLBACK TRANSACTION before_zone_hard_delete;
            END CATCH
        END

        UPDATE [master].[Zone]
        SET [bIsActive] = 0
        WHERE [iZoneId] = @iZoneId;

        COMMIT TRANSACTION;

        SELECT CAST(1 AS BIT) AS Found, CAST(0 AS BIT) AS HardDeleted, 0 AS WardsAffected;
        RETURN;
    END
END;
GO

-- ============================================================================
-- 2. [master].[sp_Ward_CRUD]
-- ============================================================================
CREATE OR ALTER PROCEDURE [master].[sp_Ward_CRUD]
(
    @sAction          VARCHAR(30),
    @iWardId          INT = NULL,
    @iZoneId          INT = NULL,
    @iWardNumber      INT = NULL,
    @sWardName        NVARCHAR(200) = NULL,
    @bIsActive        BIT = NULL,
    @bIncludeInactive BIT = 0,
    @iExcludeId       INT = NULL,
    @Limit            INT = 50,
    @Offset           INT = 0,
    @iUserId          INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @HasWardNumber BIT = CASE WHEN COL_LENGTH(N'[master].[Ward]', N'iWardNumber') IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @CreatedCol    SYSNAME = CASE
        WHEN COL_LENGTH(N'[master].[Ward]', N'dtCreated') IS NOT NULL THEN N'dtCreated'
        WHEN COL_LENGTH(N'[master].[Ward]', N'dtCreatedDate') IS NOT NULL THEN N'dtCreatedDate'
        ELSE NULL END;
    DECLARE @UpdatedCol    SYSNAME = CASE
        WHEN COL_LENGTH(N'[master].[Ward]', N'dtUpdated') IS NOT NULL THEN N'dtUpdated'
        WHEN COL_LENGTH(N'[master].[Ward]', N'dtModifiedDate') IS NOT NULL THEN N'dtModifiedDate'
        ELSE NULL END;

    DECLARE @WardNumExpr NVARCHAR(100) = CASE WHEN @HasWardNumber = 1 THEN N'ISNULL(w.[iWardNumber], w.[iWardId])' ELSE N'w.[iWardId]' END;
    DECLARE @CreatedExpr NVARCHAR(100) = CASE WHEN @CreatedCol IS NOT NULL THEN N'w.' + QUOTENAME(@CreatedCol) ELSE N'CAST(NULL AS DATETIME2)' END;
    DECLARE @UpdatedExpr NVARCHAR(100) = CASE WHEN @UpdatedCol IS NOT NULL THEN N'w.' + QUOTENAME(@UpdatedCol) ELSE N'CAST(NULL AS DATETIME2)' END;
    DECLARE @OrderExpr   NVARCHAR(100) = CASE WHEN @HasWardNumber = 1 THEN N'w.[iWardNumber] ASC, w.[iWardId] ASC' ELSE N'w.[iWardId] ASC' END;
    DECLARE @Sql         NVARCHAR(MAX);

    IF @sAction = 'GetById'
    BEGIN
        SET @Sql = N'
            SELECT
                w.[iWardId] AS Id,
                w.[iZoneId] AS ZoneId,
                z.[sZoneName] AS ZoneName,
                ' + @WardNumExpr + N' AS WardNumber,
                w.[sWardName] AS Name,
                CAST(ISNULL(w.[bIsActive], 1) AS BIT) AS IsActive,
                ' + @CreatedExpr + N' AS CreatedAt,
                ' + @UpdatedExpr + N' AS UpdatedAt,
                ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
            FROM [master].[Ward] w
            LEFT JOIN [master].[Zone] z ON w.[iZoneId] = z.[iZoneId]
            OUTER APPLY (
                SELECT COUNT(*) AS [DocumentCount]
                FROM [dms].[Documents] doc
                WHERE doc.[iWardId] = w.[iWardId]
                  AND ISNULL(doc.[bIsActive], 1) = 1
                  AND ISNULL(doc.[bIsDeleted], 0) = 0
            ) docCounts
            WHERE w.[iWardId] = @pWardId;';

        EXEC sp_executesql @Sql, N'@pWardId INT', @pWardId = @iWardId;
        RETURN;
    END

    IF @sAction = 'GetAllWithCounts'
    BEGIN
        SET @Sql = N'
            SELECT
                w.[iWardId] AS Id,
                w.[iZoneId] AS ZoneId,
                z.[sZoneName] AS ZoneName,
                ' + @WardNumExpr + N' AS WardNumber,
                w.[sWardName] AS Name,
                CAST(ISNULL(w.[bIsActive], 1) AS BIT) AS IsActive,
                ' + @CreatedExpr + N' AS CreatedAt,
                ' + @UpdatedExpr + N' AS UpdatedAt,
                ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
            FROM [master].[Ward] w
            LEFT JOIN [master].[Zone] z ON w.[iZoneId] = z.[iZoneId]
            OUTER APPLY (
                SELECT COUNT(*) AS [DocumentCount]
                FROM [dms].[Documents] doc
                WHERE doc.[iWardId] = w.[iWardId]
                  AND ISNULL(doc.[bIsActive], 1) = 1
                  AND ISNULL(doc.[bIsDeleted], 0) = 0
            ) docCounts
            WHERE (@pIncludeInactive = 1 OR ISNULL(w.[bIsActive], 1) = 1)
              AND (@pZoneId IS NULL OR @pZoneId <= 0 OR w.[iZoneId] = @pZoneId)
            ORDER BY ' + @OrderExpr + N';';

        EXEC sp_executesql @Sql,
            N'@pZoneId INT, @pIncludeInactive BIT',
            @pZoneId = @iZoneId, @pIncludeInactive = @bIncludeInactive;
        RETURN;
    END

    IF @sAction = 'GetCountPaged'
    BEGIN
        SELECT COUNT_BIG(1)
        FROM [master].[Ward] w
        WHERE (@iZoneId IS NULL OR w.[iZoneId] = @iZoneId)
          AND (@bIsActive IS NULL OR ISNULL(w.[bIsActive], 1) = @bIsActive);
        RETURN;
    END

    IF @sAction = 'GetPaged'
    BEGIN
        SET @Sql = N'
            SELECT
                w.[iWardId] AS Id,
                w.[iZoneId] AS ZoneId,
                z.[sZoneName] AS ZoneName,
                ' + @WardNumExpr + N' AS WardNumber,
                w.[sWardName] AS Name,
                CAST(ISNULL(w.[bIsActive], 1) AS BIT) AS IsActive,
                ' + @CreatedExpr + N' AS CreatedAt,
                ' + @UpdatedExpr + N' AS UpdatedAt
            FROM [master].[Ward] w
            LEFT JOIN [master].[Zone] z ON w.[iZoneId] = z.[iZoneId]
            WHERE (@pZoneId IS NULL OR w.[iZoneId] = @pZoneId)
              AND (@pIsActive IS NULL OR ISNULL(w.[bIsActive], 1) = @pIsActive)
            ORDER BY ' + @OrderExpr + N'
            OFFSET @pOffset ROWS FETCH NEXT @pLimit ROWS ONLY;';

        EXEC sp_executesql @Sql,
            N'@pZoneId INT, @pIsActive BIT, @pOffset INT, @pLimit INT',
            @pZoneId = @iZoneId, @pIsActive = @bIsActive, @pOffset = @Offset, @pLimit = @Limit;
        RETURN;
    END

    IF @sAction = 'ExistsByName'
    BEGIN
        SELECT COUNT(1)
        FROM [master].[Ward]
        WHERE ISNULL([bIsActive], 1) = 1
          AND LOWER(LTRIM(RTRIM([sWardName]))) = LOWER(LTRIM(RTRIM(@sWardName)))
          AND (@iExcludeId IS NULL OR [iWardId] <> @iExcludeId);
        RETURN;
    END

    IF @sAction = 'Create'
    BEGIN
        DECLARE @ResolvedZoneId INT = CASE WHEN @iZoneId > 0 THEN @iZoneId ELSE NULL END;
        IF @ResolvedZoneId IS NULL
        BEGIN
            DECLARE @IsWardZoneNullable BIT = (
                SELECT [is_nullable]
                FROM sys.columns
                WHERE [object_id] = OBJECT_ID(N'[master].[Ward]')
                  AND [name] = N'iZoneId'
            );
            IF @IsWardZoneNullable = 0 AND OBJECT_ID(N'[master].[Zone]', N'U') IS NOT NULL
                SELECT TOP (1) @ResolvedZoneId = [iZoneId] FROM [master].[Zone] ORDER BY [iZoneId];
        END

        DECLARE @Cols NVARCHAR(MAX) = N'[iZoneId], [sWardName], [bIsActive]';
        DECLARE @Vals NVARCHAR(MAX) = N'@pZoneId, LTRIM(RTRIM(@pName)), 1';

        IF @HasWardNumber = 1
        BEGIN
            SET @Cols += N', [iWardNumber]';
            SET @Vals += N', @pWardNumber';
        END
        IF @CreatedCol IS NOT NULL
        BEGIN
            SET @Cols += N', ' + QUOTENAME(@CreatedCol);
            SET @Vals += N', SYSDATETIME()';
        END
        IF @UpdatedCol IS NOT NULL
        BEGIN
            SET @Cols += N', ' + QUOTENAME(@UpdatedCol);
            SET @Vals += N', SYSDATETIME()';
        END
        IF COL_LENGTH(N'[master].[Ward]', N'iCreatedBy') IS NOT NULL
        BEGIN
            SET @Cols += N', [iCreatedBy]';
            SET @Vals += N', @pUserId';
        END
        IF COL_LENGTH(N'[master].[Ward]', N'iUpdatedBy') IS NOT NULL
        BEGIN
            SET @Cols += N', [iUpdatedBy]';
            SET @Vals += N', @pUserId';
        END

        DECLARE @ValidUserId INT = CASE WHEN @iUserId > 0 THEN @iUserId ELSE NULL END;
        SET @Sql = N'INSERT INTO [master].[Ward] (' + @Cols + N') VALUES (' + @Vals + N'); SELECT CAST(SCOPE_IDENTITY() AS INT) AS WardId;';
        EXEC sp_executesql @Sql,
            N'@pZoneId INT, @pWardNumber INT, @pName NVARCHAR(200), @pUserId INT',
            @pZoneId = @ResolvedZoneId, @pWardNumber = @iWardNumber, @pName = @sWardName, @pUserId = @ValidUserId;
        RETURN;
    END

    IF @sAction = 'Update'
    BEGIN
        DECLARE @SetClause NVARCHAR(MAX) = N'[sWardName] = LTRIM(RTRIM(@pName)), [iZoneId] = COALESCE(NULLIF(@pZoneId, 0), [iZoneId]), [bIsActive] = ISNULL(@pIsActive, [bIsActive])';
        IF @HasWardNumber = 1
            SET @SetClause += N', [iWardNumber] = COALESCE(NULLIF(@pWardNumber, 0), [iWardNumber])';
        IF @UpdatedCol IS NOT NULL
            SET @SetClause += N', ' + QUOTENAME(@UpdatedCol) + N' = SYSDATETIME()';
        IF COL_LENGTH(N'[master].[Ward]', N'iUpdatedBy') IS NOT NULL
            SET @SetClause += N', [iUpdatedBy] = COALESCE(@pUserId, [iUpdatedBy])';

        DECLARE @UpdUserId INT = CASE WHEN @iUserId > 0 THEN @iUserId ELSE NULL END;
        SET @Sql = N'UPDATE [master].[Ward] SET ' + @SetClause + N' WHERE [iWardId] = @pWardId; SELECT @@ROWCOUNT AS RowsAffected;';
        EXEC sp_executesql @Sql,
            N'@pWardId INT, @pZoneId INT, @pWardNumber INT, @pName NVARCHAR(200), @pIsActive BIT, @pUserId INT',
            @pWardId = @iWardId, @pZoneId = @iZoneId, @pWardNumber = @iWardNumber, @pName = @sWardName, @pIsActive = @bIsActive, @pUserId = @UpdUserId;
        RETURN;
    END

    IF @sAction = 'Activate'
    BEGIN
        UPDATE [master].[Ward]
        SET [bIsActive] = 1
        WHERE [iWardId] = @iWardId;

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END

    IF @sAction = 'Delete'
    BEGIN
        DECLARE @WardRefs INT = 0;

        IF OBJECT_ID(N'[dms].[Documents]', N'U') IS NOT NULL
            SELECT @WardRefs += COUNT(1) FROM [dms].[Documents] WHERE [iWardId] = @iWardId;

        IF OBJECT_ID(N'[dms].[DocumentIndex]', N'U') IS NOT NULL
            SELECT @WardRefs += COUNT(1) FROM [dms].[DocumentIndex] WHERE [iWardId] = @iWardId;

        IF @WardRefs = 0
        BEGIN
            BEGIN TRY
                DELETE FROM [master].[Ward] WHERE [iWardId] = @iWardId;
                SELECT @@ROWCOUNT AS RowsAffected;
                RETURN;
            END TRY
            BEGIN CATCH
                -- Fallback to soft deactivation if another table references this block
            END CATCH
        END

        UPDATE [master].[Ward]
        SET [bIsActive] = 0
        WHERE [iWardId] = @iWardId;

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END
END;
GO

-- ============================================================================
-- 3. [master].[SP_Form_Data] (Locations independent of Company Name)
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
    ELSE IF @sMode IN ('getZones', 'Zone', 'Zones')
    BEGIN
        SELECT iZoneId, sZoneName
        FROM [master].[Zone]
        WHERE ISNULL(bIsActive, 1) = 1
        ORDER BY iZoneId ASC;
    END
    ELSE IF @sMode IN ('getWards', 'Ward', 'Wards', 'Locations')
    BEGIN
        SELECT iWardId, sWardName, iZoneId
        FROM [master].[Ward]
        WHERE ISNULL(bIsActive, 1) = 1
        ORDER BY iWardNumber ASC, sWardName ASC;
    END
END;
GO
