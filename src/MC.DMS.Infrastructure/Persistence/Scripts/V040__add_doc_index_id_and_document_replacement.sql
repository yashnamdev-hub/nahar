-- ============================================================================
-- Migration: V040__add_doc_index_id_and_document_replacement.sql
-- Description: Direct relationship between DocumentIndex and Documents,
--              version history table, and document lookup by index.
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Ensure [iDocIndexId] exists on [dms].[Documents]
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[Documents]') AND name = N'iDocIndexId')
BEGIN
    ALTER TABLE [dms].[Documents] ADD [iDocIndexId] INT NULL;
END
GO

-- 2. Index on [iDocIndexId] for fast lookups
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Documents_iDocIndexId' AND object_id = OBJECT_ID(N'[dms].[Documents]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_Documents_iDocIndexId] 
    ON [dms].[Documents] ([iDocIndexId]) 
    WHERE [iDocIndexId] IS NOT NULL;
END
GO

-- 3. Backfill [iDocIndexId] from [dms].[DocumentIndex] matching [sFileNumber]
UPDATE d
SET d.[iDocIndexId] = idx.[iDocIndexId]
FROM [dms].[Documents] d
INNER JOIN [dms].[DocumentIndex] idx ON d.[sFileNumber] = idx.[sFileNumber]
WHERE d.[iDocIndexId] IS NULL;
GO

-- 4. Create [dms].[DocumentVersions] history table
IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[DocumentVersions]') AND type in (N'U'))
BEGIN
    CREATE TABLE [dms].[DocumentVersions] (
        [iVersionId]       INT IDENTITY(1,1) PRIMARY KEY,
        [iDocId]           INT NOT NULL,
        [iVersionNumber]   INT NOT NULL,
        [sFileName]        NVARCHAR(500) NOT NULL,
        [sOriginalFileName] NVARCHAR(500) NULL,
        [sFileExtension]   NVARCHAR(20) NOT NULL,
        [lFileSizeBytes]   BIGINT NOT NULL,
        [sMimeType]        NVARCHAR(100) NOT NULL,
        [sStorageKey]      NVARCHAR(1000) NOT NULL,
        [sEncryptionKeyId] NVARCHAR(100) NULL,
        [sFileHash]        NVARCHAR(64) NULL,
        [iTotalPages]      INT NULL,
        [sChangeNotes]     NVARCHAR(1000) NULL,
        [iUploadedBy]      INT NOT NULL,
        [dtCreatedAt]      DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET()
    );

    CREATE NONCLUSTERED INDEX [IX_DocumentVersions_DocId] 
    ON [dms].[DocumentVersions] ([iDocId], [iVersionNumber] DESC);
END
GO

-- 5. Stored Procedure: [dms].[sp_Document_GetByIndexId]
IF EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_Document_GetByIndexId]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_Document_GetByIndexId];
GO

CREATE PROCEDURE [dms].[sp_Document_GetByIndexId]
    @iDocIndexId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (1)
        d.*,
        ISNULL(u.[sFullName], u.[sUserName]) AS sUploaderName
    FROM [dms].[Documents] d
    LEFT JOIN [master].[User] u ON d.[iUploadedBy] = u.[iUserId]
    WHERE (
            d.[iDocIndexId] = @iDocIndexId
            OR d.[sFileNumber] = (SELECT [sFileNumber] FROM [dms].[DocumentIndex] WHERE [iDocIndexId] = @iDocIndexId)
          )
      AND d.[bIsDeleted] = 0
      AND d.[dFileSize] > 0
    ORDER BY d.[iVersion] DESC, d.[iDocId] DESC;
END;
GO
