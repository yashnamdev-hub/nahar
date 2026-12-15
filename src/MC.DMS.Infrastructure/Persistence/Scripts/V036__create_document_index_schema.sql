-- ============================================================================
-- V036: Create DocumentIndex Schema & Stored Procedures for Supervisor Intake
-- Target Database: [mc_ludhiyana_db]
-- Description: Supports Supervisor physical document intake, indexing,
--              safe metadata sync with Documents, and return date tracking.
-- ============================================================================

USE [mc_ludhiyana_db]
GO

SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

-- ----------------------------------------------------------------------------
-- 1. Create [dms].[DocumentIndex] Table
-- ----------------------------------------------------------------------------
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND type in (N'U'))
BEGIN
    CREATE TABLE [dms].[DocumentIndex] (
        [iDocIndexId]       INT IDENTITY(1,1) PRIMARY KEY,
        [sFileNumber]       NVARCHAR(100) NOT NULL UNIQUE,
        [sFileName]         NVARCHAR(500) NOT NULL,
        [iYear]             INT NOT NULL,
        [dtDocReceivedDate] DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        [dtDocReturnDate]   DATETIMEOFFSET NULL,
        [iDepartmentId]     INT NOT NULL,
        [iCategoryId]       INT NOT NULL,
        [bIsActive]         BIT NOT NULL DEFAULT 1,
        [iCreatedBy]        INT NOT NULL,
        [iUpdatedBy]        INT NULL,
        [dtCreatedDate]     DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        [dtUpdatedDate]     DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET()
    );
END
GO

-- ----------------------------------------------------------------------------
-- 2. Ensure [sFileNumber] exists on [dms].[Documents] with an index
-- ----------------------------------------------------------------------------
IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[Documents]') AND name = N'sFileNumber')
BEGIN
    ALTER TABLE [dms].[Documents] ADD [sFileNumber] NVARCHAR(100) NULL;
END
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = N'IX_Documents_sFileNumber' AND object_id = OBJECT_ID(N'[dms].[Documents]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_Documents_sFileNumber] ON [dms].[Documents] ([sFileNumber]) WHERE [sFileNumber] IS NOT NULL;
END
GO

-- ----------------------------------------------------------------------------
-- 3. Stored Procedure: [dms].[sp_Document_Index_Insert]
-- Atomically inserts index and safely syncs metadata to Documents if matching.
-- ----------------------------------------------------------------------------
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_Document_Index_Insert]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_Document_Index_Insert]
GO

CREATE PROCEDURE [dms].[sp_Document_Index_Insert]
    @sFileNumber NVARCHAR(100),
    @sFileName NVARCHAR(500),
    @iDepartmentId INT,
    @iCategoryId INT,
    @iCreatedBy INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY

        BEGIN TRANSACTION;

        -------------------------------------------------------
        -- 1. Insert into DocumentIndex
        -------------------------------------------------------
        INSERT INTO [dms].[DocumentIndex]
        (
            [sFileNumber],
            [sFileName],
            [iYear],
            [dtCreatedDate],
            [iDepartmentId],
            [iCategoryId],
            [iCreatedBy],
            [bIsActive]
        )
        VALUES
        (
            @sFileNumber,
            @sFileName,
            YEAR(GETDATE()),
            SYSDATETIME(),
            @iDepartmentId,
            @iCategoryId,
            @iCreatedBy,
            1
        );

        -- Store DocumentIndex ID
        DECLARE @iDocIndexId INT = SCOPE_IDENTITY();


        -------------------------------------------------------
        -- 2. Insert NEW record into Documents
        -------------------------------------------------------
        INSERT INTO [dms].[Documents]
        (
            [sFileNumber],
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
            @sFileNumber,              -- File Number
            @sFileName,                -- Document Title
            NULL,                      -- Hindi Title
            @sFileName,                -- File Name
            @sFileName,                -- Original File Name
            '',                        -- File Extension
            0,                         -- File Size
            '',                        -- MIME Type
            '',                        -- Storage Key
            NULL,                      -- Encryption Key

            @iCategoryId,              -- Category from DocumentIndex
            @iDepartmentId,            -- Department from DocumentIndex
            0,                         -- Zone
            NULL,                      -- Ward
            @iCreatedBy,               -- Uploaded By

            NULL,                      -- Description
            NULL,                      -- Extracted Text
            NULL,                      -- OCR Language
            NULL,                      -- OCR Confidence
            NULL,                      -- AI Classification
            NULL,                      -- AI Confidence

            1,                         -- Status
            1,                         -- Version
            0,                         -- Is Deleted

            SYSDATETIME(),             -- Created Date
            @iCreatedBy,               -- Created By
            SYSDATETIME(),             -- Updated Date

            0,                         -- File Type
            '',                        -- File Path
            1,                         -- Is Active

            NULL,                      -- Batch ID
            'Pending Agency Check',    -- Digitization Status
            0,                         -- Expected Page Count
            0,                         -- Scanned Page Count

            NULL,                      -- Total Pages
            NULL                       -- Processed Pages
        );


        -------------------------------------------------------
        -- 3. Return result
        -------------------------------------------------------
        SELECT
            @iDocIndexId AS iDocIndexId,
            SCOPE_IDENTITY() AS iDocId,
            @sFileNumber AS sFileNumber,
            200 AS StatusCode,
            'DocumentIndex and Documents records inserted successfully.'
                AS Message;


        COMMIT TRANSACTION;

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;

        THROW;
    END CATCH;
END;
GO

-- ----------------------------------------------------------------------------
-- 4. Stored Procedure: [dms].[sp_DocumentIndex_GetPaged]
-- Retrieves paginated list of DocumentIndex entries with search and filter.
-- ----------------------------------------------------------------------------
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_DocumentIndex_GetPaged]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_DocumentIndex_GetPaged]
GO

CREATE PROCEDURE [dms].[sp_DocumentIndex_GetPaged]
    @iPage          INT = 1,
    @iPageSize      INT = 20,
    @sSearchText    NVARCHAR(200) = NULL,
    @iDepartmentId  INT = NULL,
    @iCategoryId    INT = NULL,
    @iYear          INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Offset INT = (@iPage - 1) * @iPageSize;

    SELECT
        idx.[iDocIndexId],
        idx.[sFileNumber],
        idx.[sFileName],
        idx.[iYear],
        idx.[dtDocReceivedDate],
        idx.[dtDocReturnDate],
        idx.[iDepartmentId],
        dept.[sDepartmentName],
        idx.[iCategoryId],
        cat.[sCategoryName],
        idx.[bIsActive],
        idx.[iCreatedBy],
        u.[sFullName] AS sCreatedByName,
        idx.[dtCreatedDate],
        idx.[dtUpdatedDate],
        COUNT(*) OVER() AS TotalCount
    FROM [dms].[DocumentIndex] idx
    LEFT JOIN [master].[Department] dept
        ON idx.[iDepartmentId] = dept.[iDepartmentId]
    LEFT JOIN [master].[Category] cat
        ON idx.[iCategoryId] = cat.[iCategoryId]
    LEFT JOIN [master].[User] u
        ON idx.[iCreatedBy] = u.[iUserId]
    WHERE idx.[bIsActive] = 1
      AND (@iDepartmentId IS NULL OR idx.[iDepartmentId] = @iDepartmentId)
      AND (@iCategoryId IS NULL OR idx.[iCategoryId] = @iCategoryId)
      AND (@iYear IS NULL OR idx.[iYear] = @iYear)
      AND (
            @sSearchText IS NULL
            OR idx.[sFileNumber] LIKE '%' + @sSearchText + '%'
            OR idx.[sFileName]   LIKE '%' + @sSearchText + '%'
          )
    ORDER BY idx.[dtCreatedDate] DESC
    OFFSET @Offset ROWS
    FETCH NEXT @iPageSize ROWS ONLY
    FOR JSON PATH;
END;
GO

-- ----------------------------------------------------------------------------
-- 5. Stored Procedure: [dms].[sp_DocumentIndex_GetDashboardKPIs]
-- Retrieves accurate KPI metrics for the Supervisor Intake dashboard.
-- ----------------------------------------------------------------------------
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_DocumentIndex_GetDashboardKPIs]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_DocumentIndex_GetDashboardKPIs]
GO

CREATE PROCEDURE [dms].[sp_DocumentIndex_GetDashboardKPIs]
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TodayStart DATETIMEOFFSET =
        CAST(CAST(SYSDATETIMEOFFSET() AS DATE) AS DATETIMEOFFSET);

    SELECT
        (
            SELECT COUNT(*)
            FROM [dms].[DocumentIndex]
            WHERE [bIsActive] = 1
        ) AS TotalIndexCount,

        (
            SELECT COUNT(*)
            FROM [dms].[DocumentIndex]
            WHERE [bIsActive] = 1
              AND [dtCreatedDate] >= @TodayStart
        ) AS TodayIndexCount,

        (
            SELECT COUNT(*)
            FROM [dms].[DocumentIndex]
            WHERE [bIsActive] = 1
              AND [dtDocReturnDate] IS NOT NULL
        ) AS ReturnedCount,

        (
            SELECT COUNT(*)
            FROM [dms].[DocumentIndex]
            WHERE [bIsActive] = 1
              AND [dtDocReturnDate] IS NULL
        ) AS PendingReturnCount
    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
END;
GO

-- ----------------------------------------------------------------------------
-- 6. Stored Procedure: [dms].[sp_DocumentIndex_UpdateReturnDate]
-- Updates dtDocReturnDate for physical tracking.
-- ----------------------------------------------------------------------------
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dms].[sp_DocumentIndex_UpdateReturnDate]') AND type in (N'P', N'PC'))
    DROP PROCEDURE [dms].[sp_DocumentIndex_UpdateReturnDate]
GO

CREATE PROCEDURE [dms].[sp_DocumentIndex_UpdateReturnDate]
    @iDocIndexId     INT,
    @dtDocReturnDate DATETIMEOFFSET,
    @iUpdatedBy      INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[DocumentIndex]
    SET
        [dtDocReturnDate] = @dtDocReturnDate,
        [iUpdatedBy]      = @iUpdatedBy,
        [dtUpdatedDate]   = SYSDATETIMEOFFSET()
    WHERE [iDocIndexId] = @iDocIndexId
      AND [bIsActive]   = 1;

    SELECT @@ROWCOUNT AS RowsAffected;
END;
GO