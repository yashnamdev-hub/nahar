-- ============================================================================
-- Migration: V060__make_category_optional_in_index_and_documents.sql
-- Description:
--   1. Alters [dms].[DocumentIndex].[iCategoryId] to allow NULL.
--   2. Alters [dms].[Documents].[iCategoryId] to allow NULL.
--   3. Updates [dms].[sp_Document_Index_Insert] to accept optional @iCategoryId INT = NULL.
--   4. Updates [dms].[sp_DocumentUpdate] so updating a document's Category
--      automatically synchronizes [dms].[DocumentIndex].[iCategoryId].
--   5. Updates [dms].[sp_GetSupervisorList] to safely display '—' for uncategorized index records.
-- ============================================================================

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Alter [dms].[DocumentIndex].[iCategoryId] to NULL
IF EXISTS (
    SELECT 1 FROM sys.columns 
    WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') 
      AND name = N'iCategoryId' 
      AND is_nullable = 0
)
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ALTER COLUMN [iCategoryId] INT NULL;
END
GO

-- 2. Alter [dms].[Documents].[iCategoryId] to NULL
IF EXISTS (
    SELECT 1 FROM sys.columns 
    WHERE object_id = OBJECT_ID(N'[dms].[Documents]') 
      AND name = N'iCategoryId' 
      AND is_nullable = 0
)
BEGIN
    ALTER TABLE [dms].[Documents] ALTER COLUMN [iCategoryId] INT NULL;
END
GO

-- 3. Update [dms].[sp_Document_Index_Insert] with optional @iCategoryId
CREATE OR ALTER PROCEDURE [dms].[sp_Document_Index_Insert]
    @sFileNumber NVARCHAR(100),
    @sFileName NVARCHAR(500),
    @iDepartmentId INT,
    @iCategoryId INT = NULL,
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
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- 4. Update [dms].[sp_DocumentUpdate] to sync Category to linked DocumentIndex
CREATE OR ALTER PROCEDURE [dms].[sp_DocumentUpdate]
(
    @id INT,
    @title NVARCHAR(200),
    @titlePa NVARCHAR(200) = NULL,
    @fileName NVARCHAR(500),
    @originalFileName NVARCHAR(500),
    @fileExtension NVARCHAR(20),
    @fileSize DECIMAL(10,2),
    @mimeType NVARCHAR(100),
    @fileHash NVARCHAR(128) = NULL,
    @storageKey NVARCHAR(1000),
    @encryptionKeyId NVARCHAR(100) = NULL,
    @categoryId INT = NULL,
    @departmentId INT,
    @zoneId INT,
    @wardId INT = NULL,
    @description NVARCHAR(MAX) = NULL,
    @extractedText NVARCHAR(MAX) = NULL,
    @ocrLanguage NVARCHAR(20) = NULL,
    @ocrConfidence DECIMAL(5,2) = NULL,
    @aiClassification NVARCHAR(200) = NULL,
    @aiConfidence DECIMAL(5,2) = NULL,
    @statusId INT,
    @fileTypeId INT,
    @filePath NVARCHAR(1000),
    @updatedBy INT,
    @isActive BIT,
    @version INT
)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[Documents]
    SET
        sDocTitle          = @title,
        sDocTitlePa        = @titlePa,
        sFileName          = @fileName,
        sOriginalFileName  = @originalFileName,
        sFileExtension     = @fileExtension,
        dFileSize          = @fileSize,
        sMimeType          = @mimeType,
        sFileHash          = @fileHash,
        sStorageKey        = @storageKey,
        sEncryptionKeyId   = @encryptionKeyId,
        iCategoryId        = @categoryId,
        iDepartmentId      = @departmentId,
        iZoneId            = @zoneId,
        iWardId            = @wardId,
        sDescription       = @description,
        sExtractedText     = @extractedText,
        sOCRLanguage       = @ocrLanguage,
        dOCRConfidence     = @ocrConfidence,
        sAIClassification  = @aiClassification,
        dAIConfidence      = @aiConfidence,
        iStatusId          = @statusId,
        iFileTypeId        = @fileTypeId,
        sFilePath          = @filePath,
        bIsActive          = @isActive,
        iUpdatedBy         = @updatedBy,
        iVersion           = iVersion + 1,
        dtUpdatedAt        = SYSDATETIME()
    WHERE iDocId = @id
      AND iVersion = @version;

    DECLARE @rowsAffected INT = @@ROWCOUNT;

    -- Synchronize assigned Category to linked DocumentIndex record
    IF @rowsAffected > 0 AND @categoryId IS NOT NULL
    BEGIN
        UPDATE idx
        SET idx.[iCategoryId] = @categoryId,
            idx.[dtUpdatedDate] = SYSDATETIMEOFFSET()
        FROM [dms].[DocumentIndex] idx
        INNER JOIN [dms].[Documents] doc ON (idx.[iDocIndexId] = doc.[iDocIndexId] OR idx.[sFileNumber] = doc.[sFileNumber])
        WHERE doc.[iDocId] = @id;
    END

    SELECT @rowsAffected AS RowsAffected;
END;
GO

-- 5. Update [dms].[sp_GetSupervisorList]
CREATE OR ALTER PROCEDURE [dms].[sp_GetSupervisorList]
    @iPageNo             INT = 1,
    @iPageSize           INT = 20,
    @sSearchText         NVARCHAR(100) = NULL,
    @iDepartmentId       INT = NULL,
    @iCategoryId         INT = NULL,
    @iYear               INT = NULL,
    @bPendingUploadOnly  BIT = NULL,
    @dtFromDate          DATETIMEOFFSET = NULL,
    @dtToDate            DATETIMEOFFSET = NULL,
    @iCreatedBy          INT = NULL,
    @iWardId             INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @iOffset INT = (@iPageNo - 1) * @iPageSize;

    SELECT
        idx.[iDocIndexId],
        idx.[sFileNumber],
        idx.[sFileName],
        idx.[iYear],
        idx.[dtDocReceivedDate],
        idx.[dtDocReturnDate],
        idx.[sScanBy],
        idx.[dtScanDate],
        idx.[iDepartmentId],
        d.[sDepartmentName],
        idx.[iCategoryId],
        ISNULL(c.[sCategoryName], N'—') AS [sCategoryName],
        idx.[bIsActive],
        idx.[dtCreatedDate],
        idx.[dtUpdatedDate],
        idx.[iCreatedBy],
        u.[sFullName] AS [sCreatedByName],
        idx.[iZoneId],
        z.[sZoneName],
        idx.[iWardId],
        w.[sWardName],
        CASE
            WHEN EXISTS (
                SELECT 1 FROM [dms].[Documents] doc
                WHERE (doc.[iDocIndexId] = idx.[iDocIndexId] OR doc.[sFileNumber] = idx.[sFileNumber])
                  AND doc.[bIsDeleted] = 0
                  AND doc.[dFileSize] > 0
            ) THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS [bHasDocument],
        COUNT(*) OVER() AS [TotalCount]
    FROM [dms].[DocumentIndex] idx
    LEFT JOIN [master].[Department] d ON idx.[iDepartmentId] = d.[iDepartmentId]
    LEFT JOIN [master].[Category]   c ON idx.[iCategoryId]   = c.[iCategoryId]
    LEFT JOIN [master].[Zone]       z ON idx.[iZoneId]       = z.[iZoneId]
    LEFT JOIN [master].[Ward]       w ON idx.[iWardId]       = w.[iWardId]
    LEFT JOIN [master].[Users]      u ON idx.[iCreatedBy]    = u.[iUserId]
    WHERE idx.[bIsActive] = 1
      AND (
            @sSearchText IS NULL
            OR idx.[sFileNumber] LIKE '%' + @sSearchText + '%'
            OR idx.[sFileName]   LIKE '%' + @sSearchText + '%'
            OR idx.[sScanBy]     LIKE '%' + @sSearchText + '%'
          )
      AND (@iDepartmentId IS NULL OR idx.[iDepartmentId] = @iDepartmentId)
      AND (@iCategoryId IS NULL OR idx.[iCategoryId] = @iCategoryId)
      AND (@iYear IS NULL OR idx.[iYear] = @iYear)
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

