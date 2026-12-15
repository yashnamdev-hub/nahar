-- ============================================================================
-- Migration: V062__fix_metadata_entry_workflow_and_unified_sp.sql
-- Description:
--   1. Updates [dms].[sp_document_insert] so new uploads enter 'Pending Metadata'
--      status (instead of prematurely skipping to 'Pending Agency Check').
--   2. Creates unified [dms].[sp_DocumentMetadata] (@Action = 'Get', 'Save', 'MakerSubmitToQc')
--      expected by DocumentMetadataRepository.
--   3. Updates existing 4 uploaded documents (iDocId 1, 2, 3, 6) to 'Pending Metadata'.
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Fix existing documents
UPDATE [dms].[Documents]
SET 
    [sDigitizationStatus] = N'Pending Metadata',
    [iStatusId] = 16,
    [dtUpdatedAt] = SYSDATETIMEOFFSET()
WHERE [iDocId] IN (1, 2, 3, 6);
GO

-- 2. Update sp_document_insert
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

    -- Normalize File Number (auto-strip .pdf, .docx, etc.)
    DECLARE @CleanFileNum NVARCHAR(500) = LTRIM(RTRIM(@sFileNumber));
    IF LOWER(RIGHT(@CleanFileNum, 4)) IN (N'.pdf', N'.tif', N'.jpg', N'.png')
        SET @CleanFileNum = LEFT(@CleanFileNum, LEN(@CleanFileNum) - 4);
    ELSE IF LOWER(RIGHT(@CleanFileNum, 5)) IN (N'.docx', N'.tiff')
        SET @CleanFileNum = LEFT(@CleanFileNum, LEN(@CleanFileNum) - 5);

    SET @CleanFileNum = LTRIM(RTRIM(@CleanFileNum));

    -- Lookup Master DocumentIndex record
    DECLARE @TargetDocIndexId INT = NULL;
    DECLARE @IdxFileName      NVARCHAR(500) = NULL;
    DECLARE @IdxDepartmentId  INT = NULL;
    DECLARE @IdxCategoryId    INT = NULL;
    DECLARE @IdxZoneId        INT = NULL;
    DECLARE @IdxWardId        INT = NULL;
    DECLARE @IdxCreatedBy     INT = NULL;
    DECLARE @IdxScanBy        NVARCHAR(150) = NULL;
    DECLARE @IdxScanDate      DATETIMEOFFSET = NULL;

    SELECT TOP (1)
        @TargetDocIndexId = [iDocIndexId],
        @IdxFileName      = [sFileName],
        @IdxDepartmentId  = [iDepartmentId],
        @IdxCategoryId    = [iCategoryId],
        @IdxZoneId        = [iZoneId],
        @IdxWardId        = [iWardId],
        @IdxCreatedBy     = [iCreatedBy],
        @IdxScanBy        = [sScanBy],
        @IdxScanDate      = [dtScanDate]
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

    -- Resolve metadata dynamically
    DECLARE @FinalZoneId INT = COALESCE(@IdxZoneId, NULLIF(@zoneId, 0), 1);
    DECLARE @FinalWardId INT = COALESCE(@IdxWardId, @wardId);
    DECLARE @FinalDeptId INT = @IdxDepartmentId;
    DECLARE @FinalCatId  INT = @IdxCategoryId;
    DECLARE @FinalPages  INT = ISNULL(@totalPages, 1);
    IF @FinalPages < 1 SET @FinalPages = 1;

    DECLARE @FinalDocFileName NVARCHAR(500) = COALESCE(NULLIF(@IdxFileName, N''), @originalFileName, @CleanFileNum + @fileExtension);

    -- Atomic Document Insertion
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
            [iProcessedPages],      -- 38
            [sScanBy],              -- 39
            [dtScanDate]            -- 40
        )
        VALUES
        (
            @CleanFileNum,                                               -- 1:  [sFileNumber]
            @TargetDocIndexId,                                           -- 2:  [iDocIndexId]
            @title,                                                      -- 3:  [sDocTitle]
            @titlePa,                                                    -- 4:  [sDocTitlePa]
            @CleanFileNum + @fileExtension,                              -- 5:  [sFileName]
            @FinalDocFileName,                                           -- 6:  [sOriginalFileName]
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
            16,                                                          -- 23: [iStatusId] (16 = Pending)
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
            N'Pending Metadata',                                         -- 34: [sDigitizationStatus]
            @FinalPages,                                                 -- 35: [iExpectedPageCount]
            @FinalPages,                                                 -- 36: [iScannedPageCount]
            @FinalPages,                                                 -- 37: [iTotalPages]
            ISNULL(@processedPages, @FinalPages),                        -- 38: [iProcessedPages]
            @IdxScanBy,                                                  -- 39: [sScanBy]
            @IdxScanDate                                                 -- 40: [dtScanDate]
        );

        DECLARE @NewDocId INT = SCOPE_IDENTITY();

        UPDATE [dms].[DocumentIndex]
        SET [dtUpdatedDate] = SYSDATETIMEOFFSET()
        WHERE [iDocIndexId] = @TargetDocIndexId;

        COMMIT TRANSACTION;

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

-- 3. Create unified sp_DocumentMetadata
CREATE OR ALTER PROCEDURE [dms].[sp_DocumentMetadata]
(
    @Action        NVARCHAR(50),
    @iDocId        INT = NULL,
    @iCategoryId   INT = NULL,
    @iUserId       INT = NULL,
    @jsonValues    NVARCHAR(MAX) = NULL,
    @sRemarks      NVARCHAR(MAX) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- ACTION: 'Get'
    IF @Action = 'Get'
    BEGIN
        IF (@iCategoryId IS NULL AND @iDocId IS NOT NULL)
        BEGIN
            SELECT @iCategoryId = [iCategoryId]
            FROM [dms].[Documents]
            WHERE [iDocId] = @iDocId;
        END

        SELECT
            f.[iMetadataFieldId],
            f.[sFieldName],
            f.[sFieldLabel],
            f.[sDataType],
            f.[sPlaceholder],
            f.[sValidationRegex],
            f.[iMaxLength],
            cm.[bIsRequired],
            cm.[iDisplayOrder],
            dm.[sFieldValue]
        FROM [master].[DocumentCategoryMetadata] cm
        INNER JOIN [master].[DocumentMetadataField] f 
            ON cm.[iMetadataFieldId] = f.[iMetadataFieldId]
        LEFT JOIN [dms].[DocumentMetadata] dm 
            ON dm.[iDocId] = @iDocId 
           AND dm.[iMetadataFieldId] = f.[iMetadataFieldId]
        WHERE cm.[iCategoryId] = @iCategoryId
          AND cm.[bIsActive] = 1
          AND f.[bIsActive] = 1
        ORDER BY cm.[iDisplayOrder] ASC, f.[sFieldLabel] ASC;

        RETURN;
    END

    -- ACTION: 'Save'
    IF @Action = 'Save'
    BEGIN
        SET XACT_ABORT ON;
        BEGIN TRY
            BEGIN TRANSACTION;

            IF @jsonValues IS NOT NULL AND ISJSON(@jsonValues) = 1
            BEGIN
                MERGE INTO [dms].[DocumentMetadata] AS target
                USING
                (
                    SELECT
                        @iDocId AS iDocId,
                        CAST(JSON_VALUE(value, '$.FieldId') AS INT) AS iMetadataFieldId,
                        JSON_VALUE(value, '$.Value') AS sFieldValue
                    FROM OPENJSON(@jsonValues)
                    WHERE JSON_VALUE(value, '$.FieldId') IS NOT NULL
                ) AS source
                ON target.[iDocId] = source.iDocId 
               AND target.[iMetadataFieldId] = source.iMetadataFieldId
                WHEN MATCHED THEN
                    UPDATE SET
                        target.[sFieldValue] = source.sFieldValue,
                        target.[dtUpdatedDate] = SYSDATETIMEOFFSET(),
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
                        SYSDATETIMEOFFSET(),
                        SYSDATETIMEOFFSET(),
                        @iUserId
                    );
            END

            -- Sync Zone and Ward/Block back to [dms].[Documents]
            DECLARE @parsedZone NVARCHAR(200), @parsedWard NVARCHAR(200);
            
            SELECT @parsedZone = sFieldValue 
            FROM [dms].[DocumentMetadata] dm
            JOIN [master].[DocumentMetadataField] mf ON dm.iMetadataFieldId = mf.iMetadataFieldId
            WHERE dm.iDocId = @iDocId AND mf.sFieldName = 'Zone';

            SELECT @parsedWard = sFieldValue 
            FROM [dms].[DocumentMetadata] dm
            JOIN [master].[DocumentMetadataField] mf ON dm.iMetadataFieldId = mf.iMetadataFieldId
            WHERE dm.iDocId = @iDocId AND mf.sFieldName IN ('WardNumber', 'Ward', 'BlockNumber', 'Block');

            DECLARE @syncZoneId INT = NULL, @syncWardId INT = NULL;
            IF @parsedZone IS NOT NULL
            BEGIN
                SELECT TOP 1 @syncZoneId = iZoneId 
                FROM [master].[Zone] 
                WHERE sZoneName = @parsedZone 
                   OR sZoneName LIKE '%' + @parsedZone
                   OR CAST(iZoneId AS NVARCHAR(50)) = @parsedZone;
            END

            IF @parsedWard IS NOT NULL
            BEGIN
                SELECT TOP 1 @syncWardId = iWardId 
                FROM [master].[Ward] 
                WHERE sWardName = @parsedWard 
                   OR REPLACE(sWardName, N'Ward', N'Block') = @parsedWard
                   OR sWardName LIKE '%' + @parsedWard
                   OR CAST(iWardId AS NVARCHAR(50)) = @parsedWard
                   OR CAST(iWardNumber AS NVARCHAR(50)) = @parsedWard;
            END

            UPDATE [dms].[Documents]
            SET 
                [iZoneId] = COALESCE(@syncZoneId, [iZoneId]),
                [iWardId] = COALESCE(@syncWardId, [iWardId]),
                [dtUpdatedAt] = SYSDATETIMEOFFSET()
            WHERE [iDocId] = @iDocId;

            COMMIT TRANSACTION;
            SELECT 200 AS StatusCode, 'Metadata saved successfully.' AS Message;
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH

        RETURN;
    END

    -- ACTION: 'MakerSubmitToQc'
    IF @Action = 'MakerSubmitToQc'
    BEGIN
        SET XACT_ABORT ON;
        BEGIN TRY
            BEGIN TRANSACTION;

            IF NOT EXISTS (SELECT 1 FROM [dms].[Documents] WHERE [iDocId] = @iDocId AND [bIsDeleted] = 0)
            BEGIN
                RAISERROR('Document not found or has been deleted.', 16, 1);
                RETURN;
            END

            UPDATE [dms].[Documents]
            SET
                [sDigitizationStatus] = N'Pending Agency Check',
                [iStatusId] = 20,
                [dtQcSubmittedAt] = SYSDATETIMEOFFSET(),
                [dtUpdatedAt] = SYSDATETIMEOFFSET()
            WHERE [iDocId] = @iDocId;

            COMMIT TRANSACTION;
            SELECT 200 AS StatusCode, 'Document submitted to Agency Checker QC.' AS Message;
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH

        RETURN;
    END

    SELECT 400 AS StatusCode, 'Invalid Action specified.' AS Message;
END;
GO
