USE [mc_ludhiyana_db]
GO

-- ============================================================================
-- Fix: Increase sOCRLanguage column from NVARCHAR(20) to NVARCHAR(100)
-- Reason: OCR engine returns values like "Mixed (Punjabi/Hindi)" = 21 chars
--         The old column was too narrow causing SQL error 2628 (truncation).
-- Also updates sp_DocumentSaveAIOCRResult parameter to NVARCHAR(100)
-- ============================================================================

-- Step 1: Widen the column to NVARCHAR(100)
ALTER TABLE [dms].[Documents]
ALTER COLUMN [sOCRLanguage] NVARCHAR(100) NULL;
GO

-- Step 2: Drop and recreate sp_DocumentSaveAIOCRResult with NVARCHAR(100) for @sOCRLanguage
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_DocumentSaveAIOCRResult]') AND type IN (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_DocumentSaveAIOCRResult]
GO

CREATE PROCEDURE [dms].[sp_DocumentSaveAIOCRResult]
(
    @iDocumentId INT,
    @sExtractedText NVARCHAR(MAX) = NULL,
    @sOCRLanguage NVARCHAR(100) = NULL,       -- widened from 50 to 100
    @dOCRConfidence DECIMAL(5,2) = NULL,
    @sAIClassification NVARCHAR(200) = NULL,
    @dAIConfidence DECIMAL(5,2) = NULL,
    @sTags NVARCHAR(MAX) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Check Document Exists
    IF NOT EXISTS
    (
        SELECT 1
        FROM [dms].[Documents]
        WHERE iDocId = @iDocumentId
    )
    BEGIN
        SELECT
            404 AS StatusCode,
            'Document not found.' AS Message;
        RETURN;
    END;

    -- Update OCR & AI Details
    UPDATE [dms].[Documents]
    SET
        sExtractedText    = ISNULL(@sExtractedText, sExtractedText),
        sOCRLanguage      = ISNULL(@sOCRLanguage, sOCRLanguage),
        dOCRConfidence    = ISNULL(@dOCRConfidence, dOCRConfidence),
        sAIClassification = ISNULL(@sAIClassification, sAIClassification),
        dAIConfidence     = ISNULL(@dAIConfidence, dAIConfidence),
        dtUpdatedAt       = SYSDATETIME()
    WHERE iDocId = @iDocumentId;

    DECLARE @TagCount INT = 0;

    -- Insert Tags
    IF @sTags IS NOT NULL
       AND LTRIM(RTRIM(@sTags)) <> ''
    BEGIN
        INSERT INTO [dms].[DocumentTags]
        (
            iDocId,
            sTagName,
            dtCreatedDate
        )
        SELECT DISTINCT
            @iDocumentId,
            LTRIM(RTRIM(value)),
            SYSDATETIME()
        FROM STRING_SPLIT(@sTags, ',')
        WHERE LTRIM(RTRIM(value)) <> ''
          AND NOT EXISTS
          (
              SELECT 1
              FROM [dms].[DocumentTags] T
              WHERE T.iDocId = @iDocumentId
                AND T.sTagName = LTRIM(RTRIM(value))
          );

        SET @TagCount = @@ROWCOUNT;
    END;

    SELECT
        200 AS StatusCode,
        'OCR and AI result saved successfully.' AS Message,
        @iDocumentId AS DocumentId,
        @TagCount AS TagsInserted;
END;
GO

PRINT 'Done: sOCRLanguage widened to NVARCHAR(100) and sp_DocumentSaveAIOCRResult updated.';
GO
