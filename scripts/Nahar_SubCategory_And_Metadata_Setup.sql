-- ============================================================================
-- Nahar-DMS: 3-Level Taxonomy (Department -> Category -> Sub-Category)
--            + Legal Hierarchy Seed + Sector No. & File Type Metadata
-- Run this script once in SSMS against [Nahar-DMS].
-- ============================================================================

USE [Nahar-DMS];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. Create [master].[SubCategory] table if it does not exist
-- ============================================================================
IF OBJECT_ID(N'[master].[SubCategory]', N'U') IS NULL
BEGIN
    CREATE TABLE [master].[SubCategory]
    (
        [iSubCategoryId]   INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [iCategoryId]      INT NOT NULL,
        [sSubCategoryName] NVARCHAR(200) NOT NULL,
        [sDescription]     NVARCHAR(MAX) NULL,
        [bIsActive]        BIT NOT NULL CONSTRAINT [DF_SubCategory_bIsActive] DEFAULT (1),
        [dtCreatedDate]    DATETIME2(7) NOT NULL CONSTRAINT [DF_SubCategory_dtCreatedDate] DEFAULT (SYSDATETIME()),
        [dtModifiedDate]   DATETIME2(7) NOT NULL CONSTRAINT [DF_SubCategory_dtModifiedDate] DEFAULT (SYSDATETIME()),
        [rv]               ROWVERSION NOT NULL,
        CONSTRAINT [FK_SubCategory_Category] FOREIGN KEY ([iCategoryId])
            REFERENCES [master].[Category]([iCategoryId])
    );
END;
GO

-- ============================================================================
-- 2. Add iSubCategoryId, sSectorNo, sDocumentFileType to [dms].[Documents]
--    and iSubCategoryId to [dms].[DocumentIndex] (safe idempotent alters)
-- ============================================================================
IF OBJECT_ID(N'[dms].[Documents]', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'[dms].[Documents]', N'iSubCategoryId') IS NULL
        ALTER TABLE [dms].[Documents] ADD [iSubCategoryId] INT NULL;

    IF COL_LENGTH(N'[dms].[Documents]', N'sSectorNo') IS NULL
        ALTER TABLE [dms].[Documents] ADD [sSectorNo] NVARCHAR(20) NULL;

    IF COL_LENGTH(N'[dms].[Documents]', N'sDocumentFileType') IS NULL
        ALTER TABLE [dms].[Documents] ADD [sDocumentFileType] NVARCHAR(100) NULL;
END;
GO

IF OBJECT_ID(N'[dms].[DocumentIndex]', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'[dms].[DocumentIndex]', N'iSubCategoryId') IS NULL
        ALTER TABLE [dms].[DocumentIndex] ADD [iSubCategoryId] INT NULL;
END;
GO

-- ============================================================================
-- 3. Reset & Seed ONLY Legal -> (Layout, Property Document) -> Sub-Categories
-- ============================================================================
SET XACT_ABORT OFF;

IF @@TRANCOUNT > 0
    ROLLBACK TRANSACTION;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @FKs TABLE (
        [RowId]         INT IDENTITY(1,1) PRIMARY KEY,
        [ParentTable]   NVARCHAR(512) NOT NULL,
        [FkName]        SYSNAME NOT NULL,
        [DropSql]       NVARCHAR(MAX) NOT NULL,
        [AddCheckSql]   NVARCHAR(MAX) NOT NULL,
        [AddNoCheckSql] NVARCHAR(MAX) NOT NULL
    );

    INSERT INTO @FKs ([ParentTable], [FkName], [DropSql], [AddCheckSql], [AddNoCheckSql])
    SELECT
        QUOTENAME(ps.[name]) + N'.' + QUOTENAME(pt.[name]),
        fk.[name],
        N'ALTER TABLE ' + QUOTENAME(ps.[name]) + N'.' + QUOTENAME(pt.[name])
            + N' DROP CONSTRAINT ' + QUOTENAME(fk.[name]) + N';',
        N'ALTER TABLE ' + QUOTENAME(ps.[name]) + N'.' + QUOTENAME(pt.[name])
            + N' WITH CHECK ADD CONSTRAINT ' + QUOTENAME(fk.[name])
            + N' FOREIGN KEY (' + parentCols.[ColList] + N') REFERENCES '
            + QUOTENAME(rs.[name]) + N'.' + QUOTENAME(rt.[name])
            + N' (' + refCols.[ColList] + N')'
            + CASE fk.[delete_referential_action]
                WHEN 1 THEN N' ON DELETE CASCADE'
                WHEN 2 THEN N' ON DELETE SET NULL'
                WHEN 3 THEN N' ON DELETE SET DEFAULT'
                ELSE N'' END
            + CASE fk.[update_referential_action]
                WHEN 1 THEN N' ON UPDATE CASCADE'
                WHEN 2 THEN N' ON UPDATE SET NULL'
                WHEN 3 THEN N' ON UPDATE SET DEFAULT'
                ELSE N'' END
            + N';',
        N'ALTER TABLE ' + QUOTENAME(ps.[name]) + N'.' + QUOTENAME(pt.[name])
            + N' WITH NOCHECK ADD CONSTRAINT ' + QUOTENAME(fk.[name])
            + N' FOREIGN KEY (' + parentCols.[ColList] + N') REFERENCES '
            + QUOTENAME(rs.[name]) + N'.' + QUOTENAME(rt.[name])
            + N' (' + refCols.[ColList] + N')'
            + CASE fk.[delete_referential_action]
                WHEN 1 THEN N' ON DELETE CASCADE'
                WHEN 2 THEN N' ON DELETE SET NULL'
                WHEN 3 THEN N' ON DELETE SET DEFAULT'
                ELSE N'' END
            + CASE fk.[update_referential_action]
                WHEN 1 THEN N' ON UPDATE CASCADE'
                WHEN 2 THEN N' ON UPDATE SET NULL'
                WHEN 3 THEN N' ON UPDATE SET DEFAULT'
                ELSE N'' END
            + N';'
    FROM sys.foreign_keys fk
    INNER JOIN sys.tables pt ON fk.[parent_object_id] = pt.[object_id]
    INNER JOIN sys.schemas ps ON pt.[schema_id] = ps.[schema_id]
    INNER JOIN sys.tables rt ON fk.[referenced_object_id] = rt.[object_id]
    INNER JOIN sys.schemas rs ON rt.[schema_id] = rs.[schema_id]
    CROSS APPLY (
        SELECT STRING_AGG(QUOTENAME(pc.[name]), N', ') WITHIN GROUP (ORDER BY fkc.[constraint_column_id]) AS [ColList]
        FROM sys.foreign_key_columns fkc
        INNER JOIN sys.columns pc ON fkc.[parent_object_id] = pc.[object_id] AND fkc.[parent_column_id] = pc.[column_id]
        WHERE fkc.[constraint_object_id] = fk.[object_id]
    ) parentCols
    CROSS APPLY (
        SELECT STRING_AGG(QUOTENAME(rc.[name]), N', ') WITHIN GROUP (ORDER BY fkc.[constraint_column_id]) AS [ColList]
        FROM sys.foreign_key_columns fkc
        INNER JOIN sys.columns rc ON fkc.[referenced_object_id] = rc.[object_id] AND fkc.[referenced_column_id] = rc.[column_id]
        WHERE fkc.[constraint_object_id] = fk.[object_id]
    ) refCols
    WHERE fk.[referenced_object_id] IN (
        OBJECT_ID(N'[master].[SubCategory]'),
        OBJECT_ID(N'[master].[Category]'),
        OBJECT_ID(N'[master].[Department]')
    );

    DECLARE @i INT = 1, @max INT = (SELECT COUNT(*) FROM @FKs), @sql NVARCHAR(MAX);
    WHILE @i <= @max
    BEGIN
        SELECT @sql = [DropSql] FROM @FKs WHERE [RowId] = @i;
        EXEC sp_executesql @sql;
        SET @i += 1;
    END

    TRUNCATE TABLE [master].[SubCategory];
    TRUNCATE TABLE [master].[Category];
    TRUNCATE TABLE [master].[Department];

    DECLARE @ZoneId INT = NULL;
    IF OBJECT_ID(N'[master].[Zone]', N'U') IS NOT NULL
        SELECT TOP (1) @ZoneId = [iZoneId] FROM [master].[Zone] ORDER BY [iZoneId];

    IF @ZoneId IS NULL
    BEGIN
        DECLARE @IsZoneNullable BIT = (
            SELECT [is_nullable] FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[master].[Department]') AND [name] = N'iZoneId'
        );
        IF @IsZoneNullable = 0 SET @ZoneId = 1;
    END

    DECLARE @UserId INT = NULL;
    IF OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
        SELECT TOP (1) @UserId = [iUserId] FROM [master].[User] ORDER BY [iUserId];

    IF @UserId IS NULL
    BEGIN
        DECLARE @IsCreatedByNullable BIT = (
            SELECT [is_nullable] FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[master].[Department]') AND [name] = N'iCreatedBy'
        );
        IF @IsCreatedByNullable = 0 SET @UserId = 1;
    END

    DECLARE @Now DATETIME2(7) = SYSDATETIME();

    -- Department: Legal
    INSERT INTO [master].[Department]
        ([iZoneId], [sDepartmentName], [sDepartmentCode], [bIsActive], [dtCreated], [dtUpdated], [iCreatedBy], [iUpdatedBy])
    VALUES
        (@ZoneId, N'Legal', N'LEG-01', 1, @Now, @Now, @UserId, @UserId);

    DECLARE @LegalDeptId INT = CAST(SCOPE_IDENTITY() AS INT);

    -- Categories under Legal: Layout, Property Document
    INSERT INTO [master].[Category]
        ([sCategoryName], [sDescription], [bIsActive], [dtCreatedDate], [dtModifiedDate], [iDepartmentId])
    VALUES
        (N'Layout',            N'Layout and title documents', 1, @Now, @Now, @LegalDeptId),
        (N'Property Document', N'Property, litigation, mortgage, and solicitor documents', 1, @Now, @Now, @LegalDeptId);

    DECLARE @LayoutCatId INT = (SELECT [iCategoryId] FROM [master].[Category] WHERE [sCategoryName] = N'Layout' AND [iDepartmentId] = @LegalDeptId);
    DECLARE @PropCatId   INT = (SELECT [iCategoryId] FROM [master].[Category] WHERE [sCategoryName] = N'Property Document' AND [iDepartmentId] = @LegalDeptId);

    -- Sub-Categories
    INSERT INTO [master].[SubCategory]
        ([iCategoryId], [sSubCategoryName], [sDescription], [bIsActive], [dtCreatedDate], [dtModifiedDate])
    VALUES
        (@LayoutCatId, N'Title Document',          N'Layout title documents', 1, @Now, @Now),
        (@LayoutCatId, N'Company Document',        N'Layout company documents', 1, @Now, @Now),
        (@PropCatId,   N'Court Case',              N'Court case & litigation documents', 1, @Now, @Now),
        (@PropCatId,   N'Mortgage Loan',           N'Mortgage loan documents', 1, @Now, @Now),
        (@PropCatId,   N'Solicitor Correspondence', N'Solicitor correspondence records', 1, @Now, @Now);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;

-- Recreate FKs outside the transaction so NOCHECK fallback never triggers Msg 3930
DECLARE @addCheckSql NVARCHAR(MAX), @addNoCheckSql NVARCHAR(MAX), @fkName SYSNAME, @parentTable NVARCHAR(512);
SET @i = 1;
WHILE @i <= @max
BEGIN
    SELECT
        @addCheckSql   = [AddCheckSql],
        @addNoCheckSql = [AddNoCheckSql],
        @fkName        = [FkName],
        @parentTable   = [ParentTable]
    FROM @FKs
    WHERE [RowId] = @i;

    BEGIN TRY
        EXEC sp_executesql @addCheckSql;
    END TRY
    BEGIN CATCH
        EXEC sp_executesql @addNoCheckSql;
        PRINT N'WARNING: Recreated FK ' + @fkName + N' on ' + @parentTable + N' with NOCHECK.';
    END CATCH

    SET @i += 1;
END

PRINT N'SUCCESS: Seeded Legal -> (Layout, Property Document) -> 5 Sub-Categories.';
GO

-- ============================================================================
-- 4. Stored Procedure: [master].[sp_SubCategory_CRUD]
-- ============================================================================
CREATE OR ALTER PROCEDURE [master].[sp_SubCategory_CRUD]
(
    @sAction          VARCHAR(30),
    @iSubCategoryId   INT = NULL,
    @iCategoryId      INT = NULL,
    @iDepartmentId    INT = NULL,
    @sSubCategoryName NVARCHAR(200) = NULL,
    @sDescription     NVARCHAR(MAX) = NULL,
    @bIsActive        BIT = 1,
    @bIncludeInactive BIT = 0,
    @iExcludeId       INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @sAction = 'GetById'
    BEGIN
        SELECT
            sc.[iSubCategoryId] AS Id,
            sc.[sSubCategoryName] AS Name,
            sc.[sDescription] AS Description,
            CAST(ISNULL(sc.[bIsActive], 1) AS BIT) AS IsActive,
            sc.[dtCreatedDate] AS CreatedAt,
            sc.[dtModifiedDate] AS UpdatedAt,
            sc.[iCategoryId] AS CategoryId,
            c.[sCategoryName] AS CategoryName,
            c.[iDepartmentId] AS DepartmentId,
            d.[sDepartmentName] AS DepartmentName
        FROM [master].[SubCategory] sc
        LEFT JOIN [master].[Category] c ON sc.[iCategoryId] = c.[iCategoryId]
        LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
        WHERE sc.[iSubCategoryId] = @iSubCategoryId;
        RETURN;
    END

    IF @sAction = 'GetAllActive'
    BEGIN
        SELECT
            sc.[iSubCategoryId] AS Id,
            sc.[sSubCategoryName] AS Name,
            sc.[sDescription] AS Description,
            CAST(ISNULL(sc.[bIsActive], 1) AS BIT) AS IsActive,
            sc.[dtCreatedDate] AS CreatedAt,
            sc.[dtModifiedDate] AS UpdatedAt,
            sc.[iCategoryId] AS CategoryId,
            c.[sCategoryName] AS CategoryName,
            c.[iDepartmentId] AS DepartmentId,
            d.[sDepartmentName] AS DepartmentName
        FROM [master].[SubCategory] sc
        LEFT JOIN [master].[Category] c ON sc.[iCategoryId] = c.[iCategoryId]
        LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
        WHERE ISNULL(sc.[bIsActive], 1) = 1
          AND ISNULL(c.[bIsActive], 1) = 1
          AND (c.[iDepartmentId] IS NULL OR ISNULL(d.[bIsActive], 1) = 1)
        ORDER BY sc.[iCategoryId] ASC, sc.[iSubCategoryId] ASC;
        RETURN;
    END

    IF @sAction = 'GetAllWithDocumentCount'
    BEGIN
        SELECT
            sc.[iSubCategoryId] AS Id,
            sc.[sSubCategoryName] AS Name,
            sc.[sDescription] AS Description,
            CAST(ISNULL(sc.[bIsActive], 1) AS BIT) AS IsActive,
            sc.[dtCreatedDate] AS CreatedAt,
            sc.[dtModifiedDate] AS UpdatedAt,
            sc.[iCategoryId] AS CategoryId,
            c.[sCategoryName] AS CategoryName,
            c.[iDepartmentId] AS DepartmentId,
            d.[sDepartmentName] AS DepartmentName,
            ISNULL(docCounts.[DocumentCount], 0) AS DocumentCount
        FROM [master].[SubCategory] sc
        LEFT JOIN [master].[Category] c ON sc.[iCategoryId] = c.[iCategoryId]
        LEFT JOIN [master].[Department] d ON c.[iDepartmentId] = d.[iDepartmentId]
        OUTER APPLY (
            SELECT COUNT(*) AS [DocumentCount]
            FROM [dms].[Documents] doc
            WHERE doc.[iSubCategoryId] = sc.[iSubCategoryId]
              AND ISNULL(doc.[bIsActive], 1) = 1
              AND ISNULL(doc.[bIsDeleted], 0) = 0
        ) docCounts
        WHERE (@bIncludeInactive = 1 OR (ISNULL(sc.[bIsActive], 1) = 1 AND ISNULL(c.[bIsActive], 1) = 1 AND (c.[iDepartmentId] IS NULL OR ISNULL(d.[bIsActive], 1) = 1)))
          AND (@iCategoryId IS NULL OR sc.[iCategoryId] = @iCategoryId)
          AND (@iDepartmentId IS NULL OR c.[iDepartmentId] = @iDepartmentId)
        ORDER BY sc.[iCategoryId] ASC, sc.[iSubCategoryId] ASC;
        RETURN;
    END

    IF @sAction = 'ExistsByName'
    BEGIN
        SELECT COUNT(1)
        FROM [master].[SubCategory]
        WHERE ISNULL([bIsActive], 1) = 1
          AND [iCategoryId] = @iCategoryId
          AND LOWER(LTRIM(RTRIM([sSubCategoryName]))) = LOWER(LTRIM(RTRIM(@sSubCategoryName)))
          AND (@iExcludeId IS NULL OR [iSubCategoryId] <> @iExcludeId);
        RETURN;
    END

    IF @sAction = 'Create'
    BEGIN
        INSERT INTO [master].[SubCategory]
            ([iCategoryId], [sSubCategoryName], [sDescription], [bIsActive], [dtCreatedDate], [dtModifiedDate])
        VALUES
            (@iCategoryId, LTRIM(RTRIM(@sSubCategoryName)), NULLIF(LTRIM(RTRIM(@sDescription)), N''), 1, SYSDATETIME(), SYSDATETIME());

        SELECT CAST(SCOPE_IDENTITY() AS INT) AS SubCategoryId;
        RETURN;
    END

    IF @sAction = 'Update'
    BEGIN
        UPDATE [master].[SubCategory]
        SET [sSubCategoryName] = LTRIM(RTRIM(@sSubCategoryName)),
            [sDescription]     = NULLIF(LTRIM(RTRIM(@sDescription)), N''),
            [bIsActive]        = ISNULL(@bIsActive, 1),
            [dtModifiedDate]   = SYSDATETIME(),
            [iCategoryId]      = COALESCE(NULLIF(@iCategoryId, 0), [iCategoryId])
        WHERE [iSubCategoryId] = @iSubCategoryId;

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END

    IF @sAction = 'Delete'
    BEGIN
        DECLARE @Refs INT = 0;

        IF OBJECT_ID(N'[dms].[Documents]', N'U') IS NOT NULL AND COL_LENGTH(N'[dms].[Documents]', N'iSubCategoryId') IS NOT NULL
            SELECT @Refs += COUNT(1) FROM [dms].[Documents] WHERE [iSubCategoryId] = @iSubCategoryId;

        IF OBJECT_ID(N'[dms].[DocumentIndex]', N'U') IS NOT NULL AND COL_LENGTH(N'[dms].[DocumentIndex]', N'iSubCategoryId') IS NOT NULL
            SELECT @Refs += COUNT(1) FROM [dms].[DocumentIndex] WHERE [iSubCategoryId] = @iSubCategoryId;

        IF @Refs = 0
        BEGIN
            BEGIN TRY
                DELETE FROM [master].[SubCategory] WHERE [iSubCategoryId] = @iSubCategoryId;
                SELECT @@ROWCOUNT AS RowsAffected;
                RETURN;
            END TRY
            BEGIN CATCH
            END CATCH
        END

        UPDATE [master].[SubCategory]
        SET [bIsActive] = 0,
            [dtModifiedDate] = SYSDATETIME()
        WHERE [iSubCategoryId] = @iSubCategoryId;

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END
END;
GO

-- ============================================================================
-- 5. Update [master].[SP_Form_Data] to support SubCategory lookup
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
    ELSE IF @sMode IN ('SubCategory', 'getSubCategories', 'SubCategories')
    BEGIN
        SELECT sc.[iSubCategoryId], sc.[sSubCategoryName], sc.[iCategoryId]
        FROM [master].[SubCategory] sc
        INNER JOIN [master].[Category] c ON sc.[iCategoryId] = c.[iCategoryId]
        WHERE ISNULL(sc.[bIsActive], 1) = 1
          AND ISNULL(c.[bIsActive], 1) = 1
          AND (@iId IS NULL OR sc.[iCategoryId] = @iId)
        ORDER BY sc.[iCategoryId] ASC, sc.[iSubCategoryId] ASC;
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

-- ============================================================================
-- 6. Stored Procedure: [dms].[sp_Document_SaveClassificationAndMetadata]
--    Gets/saves SubCategoryId, SectorNo (R-1..R-24), and DocumentFileType
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Document_SaveClassificationAndMetadata]
(
    @sAction           VARCHAR(20),
    @iDocId            INT,
    @iSubCategoryId    INT = NULL,
    @sSectorNo         NVARCHAR(20) = NULL,
    @sDocumentFileType NVARCHAR(100) = NULL,
    @iUserId           INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @sAction = 'Get'
    BEGIN
        SELECT
            d.[iDocId] AS DocId,
            d.[iSubCategoryId] AS SubCategoryId,
            sc.[sSubCategoryName] AS SubCategoryName,
            d.[sSectorNo] AS SectorNo,
            d.[sDocumentFileType] AS DocumentFileType
        FROM [dms].[Documents] d
        LEFT JOIN [master].[SubCategory] sc ON d.[iSubCategoryId] = sc.[iSubCategoryId]
        WHERE d.[iDocId] = @iDocId;
        RETURN;
    END

    IF @sAction = 'Save'
    BEGIN
        UPDATE [dms].[Documents]
        SET [iSubCategoryId]    = @iSubCategoryId,
            [sSectorNo]         = NULLIF(LTRIM(RTRIM(@sSectorNo)), N''),
            [sDocumentFileType] = NULLIF(LTRIM(RTRIM(@sDocumentFileType)), N''),
            [dtUpdatedAt]       = SYSDATETIME(),
            [iUpdatedBy]        = COALESCE(NULLIF(@iUserId, 0), [iUpdatedBy])
        WHERE [iDocId] = @iDocId;

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END
END;
GO

-- ============================================================================
-- 7. Stored Procedure: [dms].[sp_Document_Index_SubCategory]
--    Saves & retrieves iSubCategoryId on [dms].[DocumentIndex] (and syncs
--    to linked [dms].[Documents] rows if not already set).
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Document_Index_SubCategory]
(
    @sAction        VARCHAR(20),
    @iDocIndexId    INT = NULL,
    @iSubCategoryId INT = NULL,
    @sDocIndexIds   NVARCHAR(MAX) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @sAction = 'Save'
    BEGIN
        UPDATE [dms].[DocumentIndex]
        SET [iSubCategoryId] = @iSubCategoryId,
            [dtUpdatedDate]  = SYSDATETIMEOFFSET()
        WHERE [iDocIndexId] = @iDocIndexId;

        IF @iSubCategoryId IS NOT NULL AND @iSubCategoryId > 0
        BEGIN
            UPDATE d
            SET d.[iSubCategoryId] = @iSubCategoryId,
                d.[dtUpdatedAt]    = SYSDATETIME()
            FROM [dms].[Documents] d
            WHERE d.[iDocIndexId] = @iDocIndexId
              AND d.[iSubCategoryId] IS NULL;
        END

        SELECT @@ROWCOUNT AS RowsAffected;
        RETURN;
    END

    IF @sAction = 'GetByIds'
    BEGIN
        SELECT
            idx.[iDocIndexId] AS DocIndexId,
            idx.[iSubCategoryId] AS SubCategoryId,
            sc.[sSubCategoryName] AS SubCategoryName
        FROM [dms].[DocumentIndex] idx
        LEFT JOIN [master].[SubCategory] sc ON idx.[iSubCategoryId] = sc.[iSubCategoryId]
        INNER JOIN STRING_SPLIT(ISNULL(@sDocIndexIds, N''), N',') ids
            ON TRY_CAST(LTRIM(RTRIM(ids.[value])) AS INT) = idx.[iDocIndexId];
        RETURN;
    END
END;
GO
