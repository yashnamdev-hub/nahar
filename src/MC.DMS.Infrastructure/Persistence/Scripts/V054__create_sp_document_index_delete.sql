-- ============================================================================
-- Migration: V054__create_sp_document_index_delete.sql
-- Description: Stored procedure for supervisor/admin to delete a physical
--              document index entry if a mistake was made, freeing up the
--              file number for re-entry while ensuring no active document is attached.
-- ============================================================================

IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_DocumentIndex_Delete]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_DocumentIndex_Delete]
GO

CREATE PROCEDURE [dms].[sp_DocumentIndex_Delete]
    @iDocIndexId   INT,
    @iDeletedBy    INT,
    @bIsSuperAdmin BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- 1. Check existence
    DECLARE @sFileNumber NVARCHAR(100);
    DECLARE @iCreatedBy  INT;
    DECLARE @bIsActive   BIT;

    SELECT 
        @sFileNumber = [sFileNumber],
        @iCreatedBy  = [iCreatedBy],
        @bIsActive   = [bIsActive]
    FROM [dms].[DocumentIndex]
    WHERE [iDocIndexId] = @iDocIndexId;

    IF @sFileNumber IS NULL
    BEGIN
        SELECT CAST(0 AS BIT) AS Success, 'Document index record was not found.' AS Message;
        RETURN;
    END

    IF @bIsActive = 0
    BEGIN
        SELECT CAST(0 AS BIT) AS Success, 'This document index has already been deleted.' AS Message;
        RETURN;
    END

    -- 2. Authorization check: Supervisor can only delete their own entries; SuperAdmin can delete any
    IF @bIsSuperAdmin = 0 AND @iCreatedBy <> @iDeletedBy AND @iCreatedBy > 0
    BEGIN
        SELECT CAST(0 AS BIT) AS Success, 'You cannot delete a document index that was not created by you.' AS Message;
        RETURN;
    END

    -- 3. Check for attached document
    IF EXISTS (
        SELECT 1 
        FROM [dms].[Documents]
        WHERE ([iDocIndexId] = @iDocIndexId OR [sFileNumber] = @sFileNumber)
          AND [bIsDeleted] = 0
          AND [dFileSize] > 0
    )
    BEGIN
        SELECT CAST(0 AS BIT) AS Success, 'Cannot delete index because an uploaded document file is already attached to this index. Please remove the document first.' AS Message;
        RETURN;
    END

    -- 4. Clean Delete: Remove unattached document shell and delete index record
    BEGIN TRY
        BEGIN TRANSACTION;

        -- Remove any placeholder document record mapped to this index that has no file uploaded
        DELETE FROM [dms].[Documents]
        WHERE ([iDocIndexId] = @iDocIndexId OR [sFileNumber] = @sFileNumber)
          AND ([dFileSize] IS NULL OR [dFileSize] = 0);

        -- Delete the index record so the file number is completely freed with zero duplicate key issues
        DELETE FROM [dms].[DocumentIndex]
        WHERE [iDocIndexId] = @iDocIndexId;

        COMMIT TRANSACTION;

        SELECT CAST(1 AS BIT) AS Success, 'Document index deleted successfully.' AS Message;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
