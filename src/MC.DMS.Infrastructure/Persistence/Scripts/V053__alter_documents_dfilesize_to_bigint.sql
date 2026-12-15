-- Migration V053: Alter dms.Documents.dFileSize to BIGINT and update sp_DocumentUpdate parameter
-- Reason: decimal(10,2) can only store up to 99,999,999.99 bytes (~95.36 MB). Files >= 100 MB cause arithmetic overflow.
-- BIGINT supports file sizes up to ~9 Exabytes, aligning with @fileSizeBytes BIGINT and dms.DocumentVersions.lFileSizeBytes.

IF EXISTS (
    SELECT 1 
    FROM sys.columns c
    JOIN sys.types t ON c.user_type_id = t.user_type_id
    WHERE c.object_id = OBJECT_ID('dms.Documents') 
      AND c.name = 'dFileSize' 
      AND t.name = 'decimal'
)
BEGIN
    ALTER TABLE [dms].[Documents] ALTER COLUMN [dFileSize] BIGINT NOT NULL;
    PRINT 'Altered [dms].[Documents].[dFileSize] to BIGINT NOT NULL successfully.';
END
GO

IF OBJECT_ID('dms.sp_DocumentUpdate', 'P') IS NOT NULL
BEGIN
    EXEC('
    ALTER PROCEDURE [dms].[sp_DocumentUpdate]
    (
        @id INT,
        @title NVARCHAR(200),
        @titlePa NVARCHAR(200) = NULL,
        @fileName NVARCHAR(500),
        @originalFileName NVARCHAR(500),
        @fileExtension NVARCHAR(20),
        @fileSize BIGINT = NULL,
        @fileSizeBytes BIGINT = NULL,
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

        DECLARE @resolvedFileSize BIGINT = COALESCE(@fileSizeBytes, @fileSize);

        UPDATE [dms].[Documents]
        SET
            sDocTitle          = @title,
            sDocTitlePa        = @titlePa,
            sFileName          = @fileName,
            sOriginalFileName  = @originalFileName,
            sFileExtension     = @fileExtension,
            dFileSize          = ISNULL(@resolvedFileSize, dFileSize),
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

        SELECT @@ROWCOUNT AS RowsAffected;
    END;
    ');
    PRINT 'Updated [dms].[sp_DocumentUpdate] with BIGINT file size support.';
END
GO
