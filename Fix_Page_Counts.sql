-- ============================================================
-- Retroactive Page Count Fix for mc_ludhiyana_db
-- Generated automatically by scanning physical PDF files
-- Zero deployment required: Run directly in SSMS
-- ============================================================
USE [mc_ludhiyana_db];
GO

BEGIN TRANSACTION;
BEGIN TRY
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-001.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-002.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-003.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-004.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-005.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-006.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-007.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-008.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-009.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-010.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-011.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-012.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-013.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-014.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);
    UPDATE [dms].[Documents] SET iExpectedPageCount = 1, iScannedPageCount = 1, iTotalPages = 1, iProcessedPages = 1 WHERE sFilename = 'TEST-SCAN-2026-015.pdf' AND (iTotalPages = 1 OR iTotalPages IS NULL);

    COMMIT TRANSACTION;
    PRINT 'SUCCESS: All page counts updated successfully.';
END TRY
BEGIN CATCH
    ROLLBACK TRANSACTION;
    PRINT 'ERROR: ' + ERROR_MESSAGE();
END CATCH;
GO
