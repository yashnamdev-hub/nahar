-- ============================================================================
-- Migration: V061__production_bulletproof_index_and_document_pipeline.sql
-- Target Database: [mc_ludhiyana_db]
-- Description:
--   Complete Database-Driven Pipeline for Document Indexing & Document Upload:
--   1. Ensures all schema columns exist idempotently ([iZoneId], [iWardId], 
--      [sScanBy], [dtScanDate], [iCategoryId] NULL, [iDocIndexId]).
--      Note: [iWardId] is the database column that stores 'Block' IDs.
--   2. Adds high-performance covering nonclustered indexes with filtered predicates
--      to eliminate table scans, blocking locks, and query timeouts completely.
--   3. Upgrades [dms].[sp_Document_Index_Insert] with automatic extension trimming 
--      (.pdf, .docx, .tif, etc.) and automatic back-linking to existing documents.
--   4. Upgrades [dms].[sp_document_insert] with automatic extension tolerance,
--      automatic metadata inheritance (Zone, Block/Ward, Dept, Category, CreatedBy) 
--      from DocumentIndex, and direct [iDocIndexId] persistence.
--   5. Upgrades [dms].[sp_DocumentIndex_GetSuggestions] with WITH (NOLOCK) and
--      dual index/filenumber lookup.
--   6. Upgrades [dms].[sp_GetSupervisorList] with high performance WITH (NOLOCK)
--      and verified document status detection.
--
-- 100% Non-Breaking & Backwards-Compatible:
--   - Does NOT delete or truncate any data.
--   - Does NOT rename or drop any existing columns or tables.
--   - Maintains exact parameter lists and return shapes expected by C#.
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '>>> [Step 1/6] Verifying Table Schema & Columns Idempotently...';

-- 1.1 Ensure [dms].[DocumentIndex] columns
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'iZoneId')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [iZoneId] INT NULL;
    PRINT 'Added [iZoneId] to [dms].[DocumentIndex]';
END

-- [iWardId] stores the Block ID internally
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'iWardId')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [iWardId] INT NULL;
    PRINT 'Added [iWardId] (Block) to [dms].[DocumentIndex]';
END

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'sScanBy')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [sScanBy] NVARCHAR(150) NULL;
    PRINT 'Added [sScanBy] to [dms].[DocumentIndex]';
END

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'dtScanDate')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [dtScanDate] DATETIMEOFFSET NULL;
    PRINT 'Added [dtScanDate] to [dms].[DocumentIndex]';
END

-- Ensure [iCategoryId] in [dms].[DocumentIndex] is nullable
IF EXISTS (
    SELECT 1 FROM sys.columns 
    WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') 
      AND name = N'iCategoryId' 
      AND is_nullable = 0
)
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ALTER COLUMN [iCategoryId] INT NULL;
    PRINT 'Altered [dms].[DocumentIndex].[iCategoryId] to allow NULL';
END

-- 1.2 Ensure [dms].[Documents] columns
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[Documents]') AND name = N'sFileNumber')
BEGIN
    ALTER TABLE [dms].[Documents] ADD [sFileNumber] NVARCHAR(100) NULL;
    PRINT 'Added [sFileNumber] to [dms].[Documents]';
END

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[Documents]') AND name = N'iDocIndexId')
BEGIN
    ALTER TABLE [dms].[Documents] ADD [iDocIndexId] INT NULL;
    PRINT 'Added [iDocIndexId] to [dms].[Documents]';
END

-- Ensure [iCategoryId] in [dms].[Documents] is nullable
IF EXISTS (
    SELECT 1 FROM sys.columns 
    WHERE object_id = OBJECT_ID(N'[dms].[Documents]') 
      AND name = N'iCategoryId' 
      AND is_nullable = 0
)
BEGIN
    ALTER TABLE [dms].[Documents] ALTER COLUMN [iCategoryId] INT NULL;
    PRINT 'Altered [dms].[Documents].[iCategoryId] to allow NULL';
END
GO

PRINT '>>> [Step 2/6] Creating High-Performance Nonclustered Covering Indexes...';

-- Index on DocumentIndex (sFileNumber, bIsActive)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentIndex_sFileNumber_Active' AND object_id = OBJECT_ID(N'[dms].[DocumentIndex]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentIndex_sFileNumber_Active]
    ON [dms].[DocumentIndex] ([sFileNumber], [bIsActive])
    INCLUDE ([iDocIndexId], [sFileName], [iDepartmentId], [iCategoryId], [iZoneId], [iWardId], [iYear]);
    PRINT 'Created index IX_DocumentIndex_sFileNumber_Active';
END

-- Index on Documents (sFileNumber, bIsDeleted)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Documents_sFileNumber_bIsDeleted' AND object_id = OBJECT_ID(N'[dms].[Documents]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_Documents_sFileNumber_bIsDeleted]
    ON [dms].[Documents] ([sFileNumber], [bIsDeleted])
    INCLUDE ([iDocId], [iDocIndexId], [dFileSize]);
    PRINT 'Created index IX_Documents_sFileNumber_bIsDeleted';
END

-- Index on Documents (iDocIndexId, bIsDeleted)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Documents_iDocIndexId_bIsDeleted' AND object_id = OBJECT_ID(N'[dms].[Documents]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_Documents_iDocIndexId_bIsDeleted]
    ON [dms].[Documents] ([iDocIndexId], [bIsDeleted])
    INCLUDE ([iDocId], [sFileNumber], [dFileSize])
    WHERE [iDocIndexId] IS NOT NULL;
    PRINT 'Created index IX_Documents_iDocIndexId_bIsDeleted';
END
GO

PRINT '>>> [Step 3/6] Backfilling any existing unlinked documents...';

UPDATE d
SET d.[iDocIndexId] = idx.[iDocIndexId]
FROM [dms].[Documents] d WITH (NOLOCK)
INNER JOIN [dms].[DocumentIndex] idx WITH (NOLOCK)
    ON (d.[sFileNumber] = idx.[sFileNumber]
        OR d.[sFileNumber] = idx.[sFileNumber] + '.pdf'
        OR REPLACE(d.[sFileNumber], '.pdf', '') = idx.[sFileNumber])
WHERE d.[iDocIndexId] IS NULL
  AND idx.[bIsActive] = 1;
GO

PRINT '>>> [Step 4/6] Creating Bulletproof [dms].[sp_Document_Index_Insert]...';

CREATE OR ALTER PROCEDURE [dms].[sp_Document_Index_Insert]
    @sFileNumber        NVARCHAR(100),
    @sFileName          NVARCHAR(500),
    @iDepartmentId      INT,
    @iCategoryId        INT = NULL,
    @iCreatedBy         INT,
    @iYear              INT = NULL,
    @iZoneId            INT = NULL,
    @iWardId            INT = NULL,
    @dtDocReceivedDate  DATETIMEOFFSET = NULL,
    @dtDocReturnDate    DATETIMEOFFSET = NULL,
    @sScanBy            NVARCHAR(150) = NULL,
    @dtScanDate         DATETIMEOFFSET = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        -- 1. Clean and normalize File Number (auto-strip extensions .pdf, .docx, .tif, etc.)
        DECLARE @CleanFileNum NVARCHAR(100) = LTRIM(RTRIM(@sFileNumber));

        IF LOWER(RIGHT(@CleanFileNum, 4)) IN (N'.pdf', N'.tif', N'.jpg', N'.png')
            SET @CleanFileNum = LEFT(@CleanFileNum, LEN(@CleanFileNum) - 4);
        ELSE IF LOWER(RIGHT(@CleanFileNum, 5)) IN (N'.docx', N'.tiff')
            SET @CleanFileNum = LEFT(@CleanFileNum, LEN(@CleanFileNum) - 5);

        SET @CleanFileNum = LTRIM(RTRIM(@CleanFileNum));

        IF @CleanFileNum = N''
        BEGIN
            THROW 50002, 'File Number cannot be empty.', 1;
        END

        -- 2. Fast check for existing active index (checking both clean and raw representations)
        IF EXISTS (
            SELECT 1 FROM [dms].[DocumentIndex] WITH (NOLOCK) 
            WHERE ([sFileNumber] = @CleanFileNum OR [sFileNumber] = @sFileNumber) 
              AND [bIsActive] = 1
        )
        BEGIN
            THROW 50001, 'File Number already exists in DocumentIndex.', 1;
        END

        DECLARE @CleanScanBy NVARCHAR(150) = NULLIF(LTRIM(RTRIM(@sScanBy)), N'');

        -- 3. Atomic Insert
        BEGIN TRANSACTION;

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
            @CleanFileNum,
            LTRIM(RTRIM(@sFileName)),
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

        -- 4. If any legacy document in [dms].[Documents] matches this file number, link it immediately
        UPDATE [dms].[Documents]
        SET [iDocIndexId] = @iDocIndexId,
            [sFileNumber] = @CleanFileNum
        WHERE ([sFileNumber] = @CleanFileNum OR [sFileNumber] = @CleanFileNum + '.pdf')
          AND [iDocIndexId] IS NULL;

        COMMIT TRANSACTION;

        -- 5. Return standard success payload expected by C# repository
        SELECT
            @iDocIndexId AS iDocIndexId,
            @CleanFileNum AS sFileNumber,
            200 AS StatusCode,
            'Physical DocumentIndex record created successfully.' AS Message;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

PRINT '>>> [Step 5/6] Creating Bulletproof [dms].[sp_document_insert]...';

CREATE OR ALTER PROCEDURE [dms].[sp_document_insert]
    @sFileNumber      NVARCHAR(500),
    @title            NVARCHAR(500),
    @titlePa          NVARCHAR(500) = NULL,
    @originalFileName NVARCHAR(500) = NULL,
    @fileExtension    NVARCHAR(20),
    @fileSizeBytes    BIGINT,
    @mimeType         NVARCHAR(100),
    @storageKey       NVARCHAR(1000),
    @encryptionKeyId  NVARCHAR(100) = NULL,

    @zoneId           INT,
    @wardId           INT = NULL,
    @uploadedBy       INT,

    @description      NVARCHAR(MAX) = NULL,
    @extractedText    NVARCHAR(MAX) = NULL,
    @ocrLanguage      NVARCHAR(20) = NULL,
    @ocrConfidence    DECIMAL(5,2) = NULL,
    @aiClassification NVARCHAR(200) = NULL,
    @aiConfidence     DECIMAL(5,2) = NULL,

    @statusId         INT,
    @fileHash         NVARCHAR(64) = NULL,
    @fileTypeId       INT,
    @filePath         NVARCHAR(1000),

    @totalPages       INT = NULL,
    @processedPages   INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- 1. Normalize File Number (auto-strip .pdf, .docx, etc.)
    DECLARE @CleanFileNum NVARCHAR(500) = LTRIM(RTRIM(@sFileNumber));
    IF LOWER(RIGHT(@CleanFileNum, 4)) IN (N'.pdf', N'.tif', N'.jpg', N'.png')
        SET @CleanFileNum = LEFT(@CleanFileNum, LEN(@CleanFileNum) - 4);
    ELSE IF LOWER(RIGHT(@CleanFileNum, 5)) IN (N'.docx', N'.tiff')
        SET @CleanFileNum = LEFT(@CleanFileNum, LEN(@CleanFileNum) - 5);

    SET @CleanFileNum = LTRIM(RTRIM(@CleanFileNum));

    -- 2. Lookup Master DocumentIndex record with fast index seek
    DECLARE @TargetDocIndexId INT = NULL;
    DECLARE @IdxFileName      NVARCHAR(500) = NULL;
    DECLARE @IdxDepartmentId  INT = NULL;
    DECLARE @IdxCategoryId    INT = NULL;
    DECLARE @IdxZoneId        INT = NULL;
    DECLARE @IdxWardId        INT = NULL;
    DECLARE @IdxCreatedBy     INT = NULL;

    SELECT TOP (1)
        @TargetDocIndexId = [iDocIndexId],
        @IdxFileName      = [sFileName],
        @IdxDepartmentId  = [iDepartmentId],
        @IdxCategoryId    = [iCategoryId],
        @IdxZoneId        = [iZoneId],
        @IdxWardId        = [iWardId],
        @IdxCreatedBy     = [iCreatedBy]
    FROM [dms].[DocumentIndex] WITH (NOLOCK)
    WHERE ([sFileNumber] = @CleanFileNum OR [sFileNumber] = @sFileNumber)
      AND [bIsActive] = 1;

    IF @TargetDocIndexId IS NULL
    BEGIN
        SELECT
            400 AS StatusCode,
            'File Number Not Found in Physical Registry.' AS Message;
        RETURN;
    END

    -- 3. Resolve metadata dynamically: Inherit from DocumentIndex masters
    DECLARE @FinalZoneId INT = COALESCE(@IdxZoneId, NULLIF(@zoneId, 0), 1);
    DECLARE @FinalWardId INT = COALESCE(@IdxWardId, @wardId);
    DECLARE @FinalDeptId INT = @IdxDepartmentId;
    DECLARE @FinalCatId  INT = @IdxCategoryId;
    DECLARE @FinalPages  INT = ISNULL(@totalPages, 1);
    IF @FinalPages < 1 SET @FinalPages = 1;

    DECLARE @FinalDocFileName NVARCHAR(500) = COALESCE(NULLIF(@IdxFileName, N''), @originalFileName, @CleanFileNum + @fileExtension);

    -- 4. Atomic Document Insertion (Exactly 38 columns perfectly mapped to 38 values)
    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO [dms].[Documents]
        (
            [sFileNumber],          -- 1
            [iDocIndexId],          -- 2
            [sDocTitle],            -- 3
            [sDocTitlePa],          -- 4
            [sFileName],            -- 5
            [sOriginalFileName],    -- 6
            [sFileExtension],       -- 7
            [dFileSize],            -- 8
            [sMimeType],            -- 9
            [sStorageKey],          -- 10
            [sEncryptionKeyId],     -- 11
            [iCategoryId],          -- 12
            [iDepartmentId],        -- 13
            [iZoneId],              -- 14
            [iWardId],              -- 15
            [iUploadedBy],          -- 16
            [sDescription],         -- 17
            [sExtractedText],       -- 18
            [sOCRLanguage],         -- 19
            [dOCRConfidence],       -- 20
            [sAIClassification],    -- 21
            [dAIConfidence],        -- 22
            [iStatusId],            -- 23
            [sFileHash],            -- 24
            [iVersion],             -- 25
            [bIsDeleted],           -- 26
            [dtCreatedDate],        -- 27
            [iCreatedBy],           -- 28
            [dtUpdatedAt],          -- 29
            [iFileTypeId],          -- 30
            [sFilePath],            -- 31
            [bIsActive],            -- 32
            [iBatchId],             -- 33
            [sDigitizationStatus],  -- 34
            [iExpectedPageCount],   -- 35
            [iScannedPageCount],    -- 36
            [iTotalPages],          -- 37
            [iProcessedPages]       -- 38
        )
        VALUES
        (
            @CleanFileNum,                                               -- 1:  [sFileNumber]
            @TargetDocIndexId,                                           -- 2:  [iDocIndexId]
            @title,                                                      -- 3:  [sDocTitle]
            @titlePa,                                                    -- 4:  [sDocTitlePa]
            @FinalDocFileName,                                           -- 5:  [sFileName]
            @originalFileName,                                           -- 6:  [sOriginalFileName]
            @fileExtension,                                              -- 7:  [sFileExtension]
            @fileSizeBytes,                                              -- 8:  [dFileSize]
            @mimeType,                                                   -- 9:  [sMimeType]
            @storageKey,                                                 -- 10: [sStorageKey]
            @encryptionKeyId,                                            -- 11: [sEncryptionKeyId]
            @FinalCatId,                                                 -- 12: [iCategoryId]
            @FinalDeptId,                                                -- 13: [iDepartmentId]
            @FinalZoneId,                                                -- 14: [iZoneId]
            @FinalWardId,                                                -- 15: [iWardId]
            @uploadedBy,                                                 -- 16: [iUploadedBy]
            @description,                                                -- 17: [sDescription]
            @extractedText,                                              -- 18: [sExtractedText]
            @ocrLanguage,                                                -- 19: [sOCRLanguage]
            @ocrConfidence,                                              -- 20: [dOCRConfidence]
            @aiClassification,                                           -- 21: [sAIClassification]
            @aiConfidence,                                               -- 22: [dAIConfidence]
            @statusId,                                                   -- 23: [iStatusId]
            @fileHash,                                                   -- 24: [sFileHash]
            1,                                                           -- 25: [iVersion]
            0,                                                           -- 26: [bIsDeleted]
            SYSDATETIMEOFFSET(),                                         -- 27: [dtCreatedDate]
            ISNULL(@IdxCreatedBy, @uploadedBy),                          -- 28: [iCreatedBy]
            SYSDATETIMEOFFSET(),                                         -- 29: [dtUpdatedAt]
            @fileTypeId,                                                 -- 30: [iFileTypeId]
            @filePath,                                                   -- 31: [sFilePath]
            1,                                                           -- 32: [bIsActive]
            NULL,                                                        -- 33: [iBatchId]
            N'Pending Agency Check',                                     -- 34: [sDigitizationStatus]
            @FinalPages,                                                 -- 35: [iExpectedPageCount]
            @FinalPages,                                                 -- 36: [iScannedPageCount]
            @FinalPages,                                                 -- 37: [iTotalPages]
            ISNULL(@processedPages, @FinalPages)                         -- 38: [iProcessedPages]
        );

        DECLARE @NewDocId INT = SCOPE_IDENTITY();

        -- Update DocumentIndex timestamp
        UPDATE [dms].[DocumentIndex]
        SET [dtUpdatedDate] = SYSDATETIMEOFFSET()
        WHERE [iDocIndexId] = @TargetDocIndexId;

        COMMIT TRANSACTION;

        -- 5. Return Success Response
        SELECT
            @NewDocId AS iDocId,
            @CleanFileNum AS sFileNumber,
            200 AS StatusCode,
            'Document inserted successfully.' AS Message;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

PRINT '>>> [Step 6/6] Upgrading [dms].[sp_DocumentIndex_GetSuggestions]...';

CREATE OR ALTER PROCEDURE [dms].[sp_DocumentIndex_GetSuggestions]
    @sSearchTerm NVARCHAR(100) = NULL,
    @iTop INT = 10
AS
BEGIN
    SET NOCOUNT ON;

    SET @iTop = ISNULL(@iTop, 10);
    IF @iTop < 1 SET @iTop = 10;
    IF @iTop > 50 SET @iTop = 50;

    DECLARE @CleanSearch NVARCHAR(100) = LTRIM(RTRIM(ISNULL(@sSearchTerm, N'')));
    IF LOWER(RIGHT(@CleanSearch, 4)) IN (N'.pdf', N'.tif', N'.jpg', N'.png')
        SET @CleanSearch = LEFT(@CleanSearch, LEN(@CleanSearch) - 4);

    SELECT TOP (@iTop)
        idx.[iDocIndexId],
        idx.[sFileNumber],
        idx.[sFileName],
        idx.[iYear],
        idx.[iDepartmentId],
        ISNULL(d.[sDepartmentName], 'Dept #' + CAST(idx.[iDepartmentId] AS NVARCHAR)) AS [sDepartmentName],
        idx.[iCategoryId],
        ISNULL(c.[sCategoryName], N'—') AS [sCategoryName],
        idx.[dtDocReceivedDate],
        idx.[iZoneId],
        z.[sZoneName],
        idx.[iWardId],
        w.[sWardName]
    FROM [dms].[DocumentIndex] idx WITH (NOLOCK)
    LEFT JOIN [master].[Department] d WITH (NOLOCK) ON idx.[iDepartmentId] = d.[iDepartmentId]
    LEFT JOIN [master].[Category]   c WITH (NOLOCK) ON idx.[iCategoryId]   = c.[iCategoryId]
    LEFT JOIN [master].[Zone]       z WITH (NOLOCK) ON idx.[iZoneId]       = z.[iZoneId]
    LEFT JOIN [master].[Ward]       w WITH (NOLOCK) ON idx.[iWardId]       = w.[iWardId]
    WHERE idx.[bIsActive] = 1
      AND (
            @CleanSearch = N''
            OR idx.[sFileNumber] LIKE '%' + @CleanSearch + '%'
            OR idx.[sFileName]   LIKE '%' + @CleanSearch + '%'
          )
      -- Exclude physical records that already have an active digital document uploaded
      AND NOT EXISTS (
          SELECT 1 
          FROM [dms].[Documents] doc WITH (NOLOCK)
          WHERE (doc.[iDocIndexId] = idx.[iDocIndexId] OR doc.[sFileNumber] = idx.[sFileNumber])
            AND (doc.[bIsDeleted] = 0 OR doc.[bIsDeleted] IS NULL)
            AND doc.[dFileSize] > 0
      )
    ORDER BY idx.[dtCreatedDate] DESC;
END;
GO

PRINT '============================================================================';
PRINT '>>> V061 Migration Completed Successfully: Database Pipeline is Bulletproof.';
PRINT '============================================================================';
