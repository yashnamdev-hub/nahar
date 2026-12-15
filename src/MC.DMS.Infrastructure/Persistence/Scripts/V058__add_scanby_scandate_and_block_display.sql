-- ============================================================================
-- Migration: V058__add_scanby_scandate_and_block_display.sql
-- Description:
--   1. Adds [sScanBy] and [dtScanDate] columns to [dms].[DocumentIndex]
--      (and [dms].[Documents] for sync consistency).
--   2. Updates end-user facing Master/Metadata labels from 'Ward' to 'Block'
--      while preserving internal schema/table/column names for zero-downtime compatibility.
--   3. Updates [dms].[sp_Document_Index_Insert] to accept Scan By & Scan Date
--      plus optional intake fields with backwards-compatible defaults.
--   4. Updates [dms].[sp_GetSupervisorList] to return [sScanBy], [dtScanDate],
--      support searching by Scan By and optional @iWardId (Block) filter.
--   5. Updates [dms].[sp_DocumentMetadata_Save] so Block metadata names also
--      sync cleanly to [iWardId].
-- ============================================================================

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Add [sScanBy] and [dtScanDate] to [dms].[DocumentIndex]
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

-- Also add optional tracking columns on [dms].[Documents] if absent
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

-- 2. Rename user-facing 'Ward' display strings to 'Block' in Master & Metadata definition tables
--    (Preserves [master].[Ward].[iWardId] and [master].[DocumentMetadataField].[sFieldName] internally)
IF OBJECT_ID(N'[master].[Ward]', N'U') IS NOT NULL
BEGIN
    UPDATE [master].[Ward]
    SET [sWardName] = REPLACE([sWardName], N'Ward', N'Block')
    WHERE [sWardName] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS;
END
GO

IF OBJECT_ID(N'[master].[DocumentMetadataField]', N'U') IS NOT NULL
BEGIN
    UPDATE [master].[DocumentMetadataField]
    SET
        [sFieldLabel] = CASE
            WHEN [sFieldLabel] IS NOT NULL AND [sFieldLabel] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS
                THEN REPLACE([sFieldLabel], N'Ward', N'Block')
            ELSE [sFieldLabel]
        END,
        [sPlaceholder] = CASE
            WHEN [sPlaceholder] IS NOT NULL AND [sPlaceholder] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS
                THEN REPLACE(REPLACE([sPlaceholder], N'Ward', N'Block'), N'ward', N'block')
            ELSE [sPlaceholder]
        END
    WHERE ([sFieldLabel] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS)
       OR ([sPlaceholder] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS);
END
GO

-- 3. Update [dms].[sp_Document_Index_Insert]
--    RULE: Supervisor ONLY creates DocumentIndex (never inserts into Documents).
CREATE OR ALTER PROCEDURE [dms].[sp_Document_Index_Insert]
    @sFileNumber NVARCHAR(100),
    @sFileName NVARCHAR(500),
    @iDepartmentId INT,
    @iCategoryId INT,
    @iCreatedBy INT,
    @iYear INT = NULL,
    @iZoneId INT = NULL,
    @iWardId INT = NULL,
    @dtDocReceivedDate DATETIMEOFFSET = NULL,
    @dtDocReturnDate DATETIMEOFFSET = NULL,
    @sScanBy NVARCHAR(150) = NULL,
    @dtScanDate DATETIMEOFFSET = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF EXISTS (SELECT 1 FROM [dms].[DocumentIndex] WHERE [sFileNumber] = @sFileNumber AND [bIsActive] = 1)
        BEGIN
            THROW 50001, 'File Number already exists in DocumentIndex.', 1;
        END

        DECLARE @CleanScanBy NVARCHAR(150) = NULLIF(LTRIM(RTRIM(@sScanBy)), N'');

        INSERT INTO [dms].[DocumentIndex]
        (
            [sFileNumber],
            [sFileName],
            [iYear],
            [iZoneId],
            [iWardId],
            [dtDocReceivedDate],
            [dtDocReturnDate],
            [sScanBy],
            [dtScanDate],
            [dtCreatedDate],
            [dtUpdatedDate],
            [iDepartmentId],
            [iCategoryId],
            [iCreatedBy],
            [bIsActive]
        )
        VALUES
        (
            @sFileNumber,
            @sFileName,
            COALESCE(@iYear, YEAR(GETDATE())),
            @iZoneId,
            @iWardId,
            COALESCE(@dtDocReceivedDate, SYSDATETIMEOFFSET()),
            @dtDocReturnDate,
            @CleanScanBy,
            @dtScanDate,
            SYSDATETIMEOFFSET(),
            SYSDATETIMEOFFSET(),
            @iDepartmentId,
            @iCategoryId,
            @iCreatedBy,
            1
        );

        DECLARE @iDocIndexId INT = SCOPE_IDENTITY();

        COMMIT TRANSACTION;

        SELECT
            @iDocIndexId AS iDocIndexId,
            @sFileNumber AS sFileNumber,
            200 AS StatusCode,
            'Physical DocumentIndex record created successfully.' AS Message;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- 4. Update [dms].[sp_GetSupervisorList] to return Scan By, Scan Date, Block display names, and support @iWardId filter
CREATE OR ALTER PROCEDURE [dms].[sp_GetSupervisorList]
    @sSearchTerm NVARCHAR(100) = NULL,
    @iDepartmentId INT = NULL,
    @iCategoryId INT = NULL,
    @dtFromDate DATETIME2 = NULL,
    @dtToDate DATETIME2 = NULL,
    @iPageNumber INT = 1,
    @iPageSize INT = 20,
    @bPendingUploadOnly BIT = NULL,
    @iCreatedBy INT = NULL,
    @iWardId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @iPageNumber = ISNULL(@iPageNumber, 1);
    SET @iPageSize = ISNULL(@iPageSize, 20);

    IF @iPageNumber < 1 SET @iPageNumber = 1;
    IF @iPageSize < 1 SET @iPageSize = 20;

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
        c.[sCategoryName],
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
END
GO

-- 5. Update [dms].[sp_DocumentMetadata_Save] so both Ward* and Block* metadata fields sync to [iWardId]
CREATE OR ALTER PROCEDURE [dms].[sp_DocumentMetadata_Save]
(
    @iDocId INT,
    @iUserId INT,
    @jsonValues NVARCHAR(MAX)
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        MERGE INTO [dms].[DocumentMetadata] AS target
        USING
        (
            SELECT
                @iDocId AS iDocId,
                JSON_VALUE(value, '$.FieldId') AS iMetadataFieldId,
                JSON_VALUE(value, '$.Value') AS sFieldValue
            FROM OPENJSON(@jsonValues)
            WHERE JSON_VALUE(value, '$.FieldId') IS NOT NULL
        ) AS source
        ON target.[iDocId] = source.iDocId
       AND target.[iMetadataFieldId] = source.iMetadataFieldId
        WHEN MATCHED THEN
            UPDATE SET
                target.[sFieldValue] = source.sFieldValue,
                target.[dtUpdatedDate] = SYSDATETIME(),
                target.[iUpdatedBy] = @iUserId
        WHEN NOT MATCHED THEN
            INSERT
            (
                [iDocId],
                [iMetadataFieldId],
                [sFieldValue],
                [dtCreatedDate],
                [dtUpdatedDate],
                [iUpdatedBy]
            )
            VALUES
            (
                source.iDocId,
                source.iMetadataFieldId,
                source.sFieldValue,
                SYSDATETIME(),
                SYSDATETIME(),
                @iUserId
            );

        -- Sync iZoneId and iWardId to dms.Documents if provided in metadata
        DECLARE @parsedZoneName NVARCHAR(200), @parsedWardName NVARCHAR(200);

        SELECT @parsedZoneName = sFieldValue
        FROM [dms].[DocumentMetadata] dm
        JOIN [master].[DocumentMetadataField] mf ON dm.iMetadataFieldId = mf.iMetadataFieldId
        WHERE dm.iDocId = @iDocId AND mf.sFieldName = 'Zone';

        SELECT @parsedWardName = sFieldValue
        FROM [dms].[DocumentMetadata] dm
        JOIN [master].[DocumentMetadataField] mf ON dm.iMetadataFieldId = mf.iMetadataFieldId
        WHERE dm.iDocId = @iDocId AND mf.sFieldName IN ('WardNumber', 'Ward', 'BlockNumber', 'Block');

        DECLARE @syncZoneId INT = NULL, @syncWardId INT = NULL;
        IF @parsedZoneName IS NOT NULL
        BEGIN
            SELECT TOP 1 @syncZoneId = iZoneId
            FROM [master].[Zone]
            WHERE sZoneName = @parsedZoneName
               OR sZoneName LIKE N'%' + @parsedZoneName
               OR CAST(iZoneId AS NVARCHAR(50)) = @parsedZoneName;
        END

        IF @parsedWardName IS NOT NULL
        BEGIN
            SELECT TOP 1 @syncWardId = iWardId
            FROM [master].[Ward]
            WHERE sWardName = @parsedWardName
               OR REPLACE(sWardName, N'Ward', N'Block') = @parsedWardName
               OR sWardName LIKE N'%' + @parsedWardName
               OR CAST(iWardId AS NVARCHAR(50)) = @parsedWardName
               OR CAST(iWardNumber AS NVARCHAR(50)) = @parsedWardName;
        END

        UPDATE [dms].[Documents]
        SET
            [iZoneId] = COALESCE(@syncZoneId, [iZoneId]),
            [iWardId] = COALESCE(@syncWardId, [iWardId]),
            [dtUpdatedAt] = SYSDATETIME()
        WHERE [iDocId] = @iDocId;

        COMMIT TRANSACTION;

        SELECT 200 AS StatusCode, 'Metadata saved successfully.' AS Message;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

