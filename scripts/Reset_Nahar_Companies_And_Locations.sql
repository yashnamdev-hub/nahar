-- ============================================================================
-- Nahar-DMS: Reset & Seed Company Names ([master].[Zone])
--            and Locations ([master].[Ward])
-- 17 Company Names + 22 Locations
-- ============================================================================

USE [Nahar-DMS];
GO

SET NOCOUNT ON;
SET XACT_ABORT OFF;

BEGIN TRY
    BEGIN TRANSACTION;

    -- ------------------------------------------------------------------------
    -- 1. Capture & temporarily drop FKs referencing [master].[Ward] or [master].[Zone]
    -- ------------------------------------------------------------------------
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
        OBJECT_ID(N'[master].[Ward]'),
        OBJECT_ID(N'[master].[Zone]')
    );

    DECLARE @i INT = 1, @max INT = (SELECT COUNT(*) FROM @FKs), @sql NVARCHAR(MAX);
    WHILE @i <= @max
    BEGIN
        SELECT @sql = [DropSql] FROM @FKs WHERE [RowId] = @i;
        EXEC sp_executesql @sql;
        SET @i += 1;
    END

    -- ------------------------------------------------------------------------
    -- 2. Truncate existing Locations ([master].[Ward]) and Companies ([master].[Zone])
    -- ------------------------------------------------------------------------
    TRUNCATE TABLE [master].[Ward];
    TRUNCATE TABLE [master].[Zone];

    -- ------------------------------------------------------------------------
    -- 3. Insert 17 Company Names into [master].[Zone]
    -- ------------------------------------------------------------------------
    DECLARE @UserId INT = NULL;
    IF OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
        SELECT TOP (1) @UserId = [iUserId] FROM [master].[User] ORDER BY [iUserId];

    DECLARE @HasZoneCode BIT = CASE WHEN COL_LENGTH(N'[master].[Zone]', N'sZoneCode') IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @ZCreatedCol SYSNAME = CASE
        WHEN COL_LENGTH(N'[master].[Zone]', N'dtCreated') IS NOT NULL THEN N'dtCreated'
        WHEN COL_LENGTH(N'[master].[Zone]', N'dtCreatedDate') IS NOT NULL THEN N'dtCreatedDate'
        ELSE NULL END;
    DECLARE @ZUpdatedCol SYSNAME = CASE
        WHEN COL_LENGTH(N'[master].[Zone]', N'dtUpdated') IS NOT NULL THEN N'dtUpdated'
        WHEN COL_LENGTH(N'[master].[Zone]', N'dtModifiedDate') IS NOT NULL THEN N'dtModifiedDate'
        ELSE NULL END;

    DECLARE @Companies TABLE ([SortOrder] INT, [CompanyCode] NVARCHAR(20), [CompanyName] NVARCHAR(200));
    INSERT INTO @Companies ([SortOrder], [CompanyCode], [CompanyName])
    VALUES
        (1,  N'CMP-01', N'Nahar Builders Ltd'),
        (2,  N'CMP-02', N'Nahar Builders & Developers Ltd'),
        (3,  N'CMP-03', N'Nahar Construcatios Ltd'),
        (4,  N'CMP-04', N'Nahar Builders'),
        (5,  N'CMP-05', N'Nahar Excalibur Project Pvt Ltd'),
        (6,  N'CMP-06', N'Nahar& Seth Jogani Associates'),
        (7,  N'CMP-07', N'Nahar Associates'),
        (8,  N'CMP-08', N'Nahar Builders (India)'),
        (9,  N'CMP-09', N'Nahar Construcatios (Pune)'),
        (10, N'CMP-10', N'Nahar & Seth Associates'),
        (11, N'CMP-11', N'Shah & Nahar Associates'),
        (12, N'CMP-12', N'Noble Contrstucations'),
        (13, N'CMP-13', N'Poompuhar Real Estate Pvt Ltd'),
        (14, N'CMP-14', N'Nahar Construcatios Pvt Ltd'),
        (15, N'CMP-15', N'Nahar Development'),
        (16, N'CMP-16', N'Nahar Homes L.L.P'),
        (17, N'CMP-17', N'Nahar Developers');

    DECLARE @ZCols NVARCHAR(MAX) = N'[sZoneName], [bIsActive]';
    DECLARE @ZSel  NVARCHAR(MAX) = N'c.[CompanyName], 1';
    IF @HasZoneCode = 1 BEGIN SET @ZCols += N', [sZoneCode]'; SET @ZSel += N', c.[CompanyCode]'; END
    IF @ZCreatedCol IS NOT NULL BEGIN SET @ZCols += N', ' + QUOTENAME(@ZCreatedCol); SET @ZSel += N', SYSDATETIME()'; END
    IF @ZUpdatedCol IS NOT NULL BEGIN SET @ZCols += N', ' + QUOTENAME(@ZUpdatedCol); SET @ZSel += N', SYSDATETIME()'; END
    IF COL_LENGTH(N'[master].[Zone]', N'iCreatedBy') IS NOT NULL BEGIN SET @ZCols += N', [iCreatedBy]'; SET @ZSel += N', @pUserId'; END
    IF COL_LENGTH(N'[master].[Zone]', N'iUpdatedBy') IS NOT NULL BEGIN SET @ZCols += N', [iUpdatedBy]'; SET @ZSel += N', @pUserId'; END

    DECLARE @ZoneInsertSql NVARCHAR(MAX) =
        N'INSERT INTO [master].[Zone] (' + @ZCols + N') SELECT ' + @ZSel + N' FROM @Companies c ORDER BY c.[SortOrder];';
    -- Note: Use temp table because table variables are scoped locally
    SELECT * INTO #CompaniesSeed FROM @Companies;
    SET @ZoneInsertSql =
        N'INSERT INTO [master].[Zone] (' + @ZCols + N') SELECT ' + @ZSel + N' FROM #CompaniesSeed c ORDER BY c.[SortOrder];';
    EXEC sp_executesql @ZoneInsertSql, N'@pUserId INT', @pUserId = @UserId;
    DROP TABLE #CompaniesSeed;

    -- ------------------------------------------------------------------------
    -- 4. Insert 22 Locations into [master].[Ward] (linked to first Company)
    -- ------------------------------------------------------------------------
    DECLARE @DefaultZoneId INT = (SELECT TOP (1) [iZoneId] FROM [master].[Zone] ORDER BY [iZoneId]);

    CREATE TABLE #LocationsSeed ([LocNum] INT, [LocName] NVARCHAR(200));
    INSERT INTO #LocationsSeed ([LocNum], [LocName])
    VALUES
        (1,  N'Chandivali'),
        (2,  N'Mahalaxmi'),
        (3,  N'Chembur'),
        (4,  N'Walkeshwar'),
        (5,  N'Tardeo'),
        (6,  N'Santacruz'),
        (7,  N'Varsova'),
        (8,  N'Bandra'),
        (9,  N'Lower Parel'),
        (10, N'Chakala'),
        (11, N'Malad'),
        (12, N'Chennai'),
        (13, N'Hadpsar (Pune)'),
        (14, N'Balewadi (Pune)'),
        (15, N'Ahmedabad'),
        (16, N'Oshiwara'),
        (17, N'Agripada'),
        (18, N'Andheri'),
        (19, N'Mahim'),
        (20, N'Nallasopara'),
        (21, N'Mulund'),
        (22, N'Prabhadevi');

    DECLARE @HasWardNumber BIT = CASE WHEN COL_LENGTH(N'[master].[Ward]', N'iWardNumber') IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @WCreatedCol SYSNAME = CASE
        WHEN COL_LENGTH(N'[master].[Ward]', N'dtCreated') IS NOT NULL THEN N'dtCreated'
        WHEN COL_LENGTH(N'[master].[Ward]', N'dtCreatedDate') IS NOT NULL THEN N'dtCreatedDate'
        ELSE NULL END;
    DECLARE @WUpdatedCol SYSNAME = CASE
        WHEN COL_LENGTH(N'[master].[Ward]', N'dtUpdated') IS NOT NULL THEN N'dtUpdated'
        WHEN COL_LENGTH(N'[master].[Ward]', N'dtModifiedDate') IS NOT NULL THEN N'dtModifiedDate'
        ELSE NULL END;

    DECLARE @WCols NVARCHAR(MAX) = N'[iZoneId], [sWardName], [bIsActive]';
    DECLARE @WSel  NVARCHAR(MAX) = N'@pZoneId, l.[LocName], 1';
    IF @HasWardNumber = 1 BEGIN SET @WCols += N', [iWardNumber]'; SET @WSel += N', l.[LocNum]'; END
    IF @WCreatedCol IS NOT NULL BEGIN SET @WCols += N', ' + QUOTENAME(@WCreatedCol); SET @WSel += N', SYSDATETIME()'; END
    IF @WUpdatedCol IS NOT NULL BEGIN SET @WCols += N', ' + QUOTENAME(@WUpdatedCol); SET @WSel += N', SYSDATETIME()'; END
    IF COL_LENGTH(N'[master].[Ward]', N'iCreatedBy') IS NOT NULL BEGIN SET @WCols += N', [iCreatedBy]'; SET @WSel += N', @pUserId'; END
    IF COL_LENGTH(N'[master].[Ward]', N'iUpdatedBy') IS NOT NULL BEGIN SET @WCols += N', [iUpdatedBy]'; SET @WSel += N', @pUserId'; END

    DECLARE @WardInsertSql NVARCHAR(MAX) =
        N'INSERT INTO [master].[Ward] (' + @WCols + N') SELECT ' + @WSel + N' FROM #LocationsSeed l ORDER BY l.[LocNum];';
    EXEC sp_executesql @WardInsertSql, N'@pZoneId INT, @pUserId INT', @pZoneId = @DefaultZoneId, @pUserId = @UserId;
    DROP TABLE #LocationsSeed;

    -- ------------------------------------------------------------------------
    -- 5. Update Sidebar menu label for 'settings' to 'Settings / Locations'
    -- ------------------------------------------------------------------------
    IF OBJECT_ID(N'[master].[MenuItem]', N'U') IS NOT NULL
    BEGIN
        UPDATE [master].[MenuItem]
        SET [sLabel] = N'Settings / Locations'
        WHERE [sMenuKey] = N'settings';
    END

    -- ------------------------------------------------------------------------
    -- 6. Recreate Foreign Keys
    -- ------------------------------------------------------------------------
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
            PRINT N'WARNING: Recreated FK ' + @fkName + N' on ' + @parentTable + N' with NOCHECK because legacy rows reference old IDs.';
        END CATCH

        SET @i += 1;
    END

    COMMIT TRANSACTION;
    PRINT N'SUCCESS: Seeded 17 Company Names ([master].[Zone]) and 22 Locations ([master].[Ward]).';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

-- Verify inserted rows
SELECT [iZoneId] AS [CompanyId], [sZoneName] AS [CompanyName], [bIsActive]
FROM [master].[Zone]
ORDER BY [iZoneId];

SELECT [iWardId] AS [LocationId], [iZoneId] AS [CompanyId], [sWardName] AS [LocationName], [bIsActive]
FROM [master].[Ward]
ORDER BY [iWardId];
GO
