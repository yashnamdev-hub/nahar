-- ============================================================================
-- Nahar DMS: Update DocumentIndex & Document Upload Stored Procedures
-- Target Database: [Nahar-DMS]
-- ============================================================================
-- Updates:
--   1. Idempotently ensures [iSubCategoryId] exists on [dms].[DocumentIndex]
--      and [dms].[Documents].
--   2. Upgrades [dms].[sp_Document_Index_Insert] to accept @iSubCategoryId
--      (used by both Physical Intake form AND Excel Bulk Import).
--   3. Upgrades [dms].[sp_document_insert] to inherit iSubCategoryId from
--      [dms].[DocumentIndex] when a scanned PDF is uploaded.
--   4. Ensures [dms].[sp_Document_Index_SubCategory] exists.
-- ============================================================================

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'iSubCategoryId')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [iSubCategoryId] INT NULL;
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[Documents]') AND name = N'iSubCategoryId')
BEGIN
    ALTER TABLE [dms].[Documents] ADD [iSubCategoryId] INT NULL;
END;
GO

-- ============================================================================
-- 1. [dms].[sp_Document_Index_Insert] (supports @iSubCategoryId)
-- ============================================================================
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
    @dtScanDate         DATETIMEOFFSET = NULL,
    @iSubCategoryId     INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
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

        IF EXISTS (
            SELECT 1 FROM [dms].[DocumentIndex] WITH (NOLOCK)
            WHERE ([sFileNumber] = @CleanFileNum OR [sFileNumber] = @sFileNumber)
              AND [bIsActive] = 1
        )
        BEGIN
            THROW 50001, 'File Number already exists in DocumentIndex.', 1;
        END

        DECLARE @CleanScanBy NVARCHAR(150) = NULLIF(LTRIM(RTRIM(@sScanBy)), N'');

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
            [iSubCategoryId],
            [iCreatedBy],
            [bIsActive]
        )
        VALUES
        (
            @CleanFileNum,
            LTRIM(RTRIM(ISNULL(@sFileName, N''))),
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
            @iSubCategoryId,
            @iCreatedBy,
            1
        );

        DECLARE @iDocIndexId INT = SCOPE_IDENTITY();

        UPDATE [dms].[Documents]
        SET [iDocIndexId]    = @iDocIndexId,
            [sFileNumber]    = @CleanFileNum,
            [iSubCategoryId] = COALESCE([iSubCategoryId], @iSubCategoryId)
        WHERE ([sFileNumber] = @CleanFileNum OR [sFileNumber] = @CleanFileNum + '.pdf')
          AND [iDocIndexId] IS NULL;

        COMMIT TRANSACTION;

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

-- ============================================================================
-- 2. [dms].[sp_document_insert] (inherits iSubCategoryId from DocumentIndex)
-- ============================================================================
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

    DECLARE @CleanFileNum NVARCHAR(500) = LTRIM(RTRIM(@sFileNumber));
    IF LOWER(RIGHT(@CleanFileNum, 4)) IN (N'.pdf', N'.tif', N'.jpg', N'.png')
        SET @CleanFileNum = LEFT(@CleanFileNum, LEN(@CleanFileNum) - 4);
    ELSE IF LOWER(RIGHT(@CleanFileNum, 5)) IN (N'.docx', N'.tiff')
        SET @CleanFileNum = LEFT(@CleanFileNum, LEN(@CleanFileNum) - 5);

    SET @CleanFileNum = LTRIM(RTRIM(@CleanFileNum));

    DECLARE @TargetDocIndexId INT = NULL;
    DECLARE @IdxFileName      NVARCHAR(500) = NULL;
    DECLARE @IdxDepartmentId  INT = NULL;
    DECLARE @IdxCategoryId    INT = NULL;
    DECLARE @IdxSubCategoryId INT = NULL;
    DECLARE @IdxZoneId        INT = NULL;
    DECLARE @IdxWardId        INT = NULL;
    DECLARE @IdxCreatedBy     INT = NULL;

    SELECT TOP (1)
        @TargetDocIndexId = [iDocIndexId],
        @IdxFileName      = [sFileName],
        @IdxDepartmentId  = [iDepartmentId],
        @IdxCategoryId    = [iCategoryId],
        @IdxSubCategoryId = [iSubCategoryId],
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

    DECLARE @FinalZoneId   INT = COALESCE(@IdxZoneId, NULLIF(@zoneId, 0), 1);
    DECLARE @FinalWardId   INT = COALESCE(@IdxWardId, @wardId);
    DECLARE @FinalDeptId   INT = @IdxDepartmentId;
    DECLARE @FinalCatId    INT = @IdxCategoryId;
    DECLARE @FinalSubCatId INT = @IdxSubCategoryId;
    DECLARE @FinalPages    INT = ISNULL(@totalPages, 1);
    IF @FinalPages < 1 SET @FinalPages = 1;

    DECLARE @FinalDocFileName NVARCHAR(500) = COALESCE(NULLIF(@IdxFileName, N''), @originalFileName, @CleanFileNum + @fileExtension);

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO [dms].[Documents]
        (
            [sFileNumber],
            [iDocIndexId],
            [sDocTitle],
            [sDocTitlePa],
            [sFileName],
            [sOriginalFileName],
            [sFileExtension],
            [dFileSize],
            [sMimeType],
            [sStorageKey],
            [sEncryptionKeyId],
            [iCategoryId],
            [iSubCategoryId],
            [iDepartmentId],
            [iZoneId],
            [iWardId],
            [iUploadedBy],
            [sDescription],
            [sExtractedText],
            [sOCRLanguage],
            [dOCRConfidence],
            [sAIClassification],
            [dAIConfidence],
            [iStatusId],
            [sFileHash],
            [iVersion],
            [bIsDeleted],
            [dtCreatedDate],
            [iCreatedBy],
            [dtUpdatedAt],
            [iFileTypeId],
            [sFilePath],
            [bIsActive],
            [iBatchId],
            [sDigitizationStatus],
            [iExpectedPageCount],
            [iScannedPageCount],
            [iTotalPages],
            [iProcessedPages]
        )
        VALUES
        (
            @CleanFileNum,
            @TargetDocIndexId,
            @title,
            @titlePa,
            @FinalDocFileName,
            @originalFileName,
            @fileExtension,
            @fileSizeBytes,
            @mimeType,
            @storageKey,
            @encryptionKeyId,
            @FinalCatId,
            @FinalSubCatId,
            @FinalDeptId,
            @FinalZoneId,
            @FinalWardId,
            @uploadedBy,
            @description,
            @extractedText,
            @ocrLanguage,
            @ocrConfidence,
            @aiClassification,
            @aiConfidence,
            16,
            @fileHash,
            1,
            0,
            SYSDATETIMEOFFSET(),
            ISNULL(@IdxCreatedBy, @uploadedBy),
            SYSDATETIMEOFFSET(),
            @fileTypeId,
            @filePath,
            1,
            NULL,
            N'Pending Metadata',
            @FinalPages,
            @FinalPages,
            @FinalPages,
            ISNULL(@processedPages, @FinalPages)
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

-- ============================================================================
-- 3. [dms].[sp_Document_Index_SubCategory] (used by GetPaged & fallback Save)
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

-- ============================================================================
-- 4. Fix any newly uploaded document stuck in 'Pending Agency Check' before Metadata
-- ============================================================================
UPDATE [dms].[Documents]
SET [sDigitizationStatus] = N'Pending Metadata',
    [iStatusId]           = 16,
    [dtUpdatedAt]         = SYSDATETIMEOFFSET()
WHERE [sDigitizationStatus] = N'Pending Agency Check'
  AND [iDocId] NOT IN (SELECT DISTINCT [iDocId] FROM [dms].[DocumentMetadata] WHERE [iDocId] IS NOT NULL)
  AND [sSectorNo] IS NULL;
GO
