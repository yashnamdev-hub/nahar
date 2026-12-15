USE [mc_ludhiyana_db]
GO

SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

-- ============================================================================
-- 1. Stored Procedure: sp_document_save_ai_ocr_result
-- Consolidated procedure to update OCR text, confidence, AI classification, 
-- confidence, and merge tags into [Document].[document_tags] in ONE call!
-- ============================================================================
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_document_save_ai_ocr_result]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_document_save_ai_ocr_result]
GO
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[sp_document_save_ai_ocr_result]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dbo].[sp_document_save_ai_ocr_result]
GO

CREATE PROCEDURE [dms].[sp_document_save_ai_ocr_result]
    @documentId INT,
    @extractedText NVARCHAR(MAX) = NULL,
    @ocrLanguage NVARCHAR(50) = NULL,
    @ocrConfidence DECIMAL(5,2) = NULL,
    @aiClassification NVARCHAR(200) = NULL,
    @aiConfidence DECIMAL(5,2) = NULL,
    @tags NVARCHAR(MAX) = NULL  -- Comma-separated tags, e.g. "Property, Tax, Receipt"
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Update Document fields
    UPDATE [dms].[Documents]
    SET sExtractedText    = ISNULL(@extractedText, sExtractedText),
        sOCRLanguage      = ISNULL(@ocrLanguage, sOCRLanguage),
        dOCRConfidence    = ISNULL(@ocrConfidence, dOCRConfidence),
        sAIClassification = ISNULL(@aiClassification, sAIClassification),
        dAIConfidence     = ISNULL(@aiConfidence, dAIConfidence),
        dtUpdatedAt       = SYSDATETIME()
    WHERE iDocId = @documentId;

    -- 2. Merge Tags if provided
    IF @tags IS NOT NULL AND LEN(TRIM(@tags)) > 0
    BEGIN
        INSERT INTO [Document].[document_tags] (udocument_id, stag_name, dtcreated_at)
        SELECT DISTINCT @documentId, TRIM(value), SYSDATETIME()
        FROM STRING_SPLIT(@tags, ',')
        WHERE TRIM(value) <> ''
          AND NOT EXISTS (
              SELECT 1 FROM [Document].[document_tags] t
              WHERE t.udocument_id = @documentId AND t.stag_name = TRIM(value)
          );
    END

    SELECT @@ROWCOUNT AS RowsAffected;
END
GO


-- ============================================================================
-- 2. Stored Procedure: sp_document_get_by_id
-- Retrieves document record by iDocId
-- ============================================================================
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_document_get_by_id]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_document_get_by_id]
GO
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[sp_document_get_by_id]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dbo].[sp_document_get_by_id]
GO

CREATE PROCEDURE [dms].[sp_document_get_by_id]
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        iDocId AS uid,
        sDocTitle AS stitle,
        sDocTitlePa AS stitle_pa,
        sFileName AS sfile_name,
        sFileExtension AS sfile_extension,
        dFileSize AS lfile_size_bytes,
        sMimeType AS smime_type,
        sStorageKey AS sstorage_key,
        sEncryptionKeyId AS sencryption_key_id,
        iCategoryId AS ucategory_id,
        iDepartmentId AS udepartment_id,
        iZoneId AS uzone_id,
        iWardId AS uward_id,
        iUploadedBy AS uuploaded_by,
        sDescription AS tdescription,
        sExtractedText AS textracted_text,
        sOCRLanguage AS socr_language,
        dOCRConfidence AS dcocr_confidence,
        sAIClassification AS sai_classification,
        dAIConfidence AS dcai_confidence,
        CAST(iStatusId AS NVARCHAR(50)) AS sstatus,
        bIsDeleted AS bis_deleted,
        dtDeletedAt AS dtdeleted_at,
        iDeletedBy AS udeleted_by,
        dtRetentionExpiresAt AS dtretention_expires_at,
        iVersion AS iVersion,
        dtCreatedDate AS dtcreated_date,
        dtUpdatedAt AS dtupdated_at
    FROM [dms].[Documents]
    WHERE iDocId = @id;
END
GO
