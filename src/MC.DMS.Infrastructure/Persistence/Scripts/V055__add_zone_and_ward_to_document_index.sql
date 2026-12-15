-- ============================================================================
-- Migration: V055__add_zone_and_ward_to_document_index.sql
-- Description: Adds [iZoneId] and [iWardId] columns to [dms].[DocumentIndex]
--              and updates [dms].[sp_GetSupervisorList] to return Zone and Ward names.
-- ============================================================================

-- 1. Ensure [iZoneId] exists on [dms].[DocumentIndex]
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'iZoneId')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [iZoneId] INT NULL;
END
GO

-- 2. Ensure [iWardId] exists on [dms].[DocumentIndex]
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dms].[DocumentIndex]') AND name = N'iWardId')
BEGIN
    ALTER TABLE [dms].[DocumentIndex] ADD [iWardId] INT NULL;
END
GO

-- 3. Create indexes for performance if not existing
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentIndex_iZoneId' AND object_id = OBJECT_ID(N'[dms].[DocumentIndex]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentIndex_iZoneId] ON [dms].[DocumentIndex] ([iZoneId]) WHERE [iZoneId] IS NOT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentIndex_iWardId' AND object_id = OBJECT_ID(N'[dms].[DocumentIndex]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentIndex_iWardId] ON [dms].[DocumentIndex] ([iWardId]) WHERE [iWardId] IS NOT NULL;
END
GO

-- 4. Update [dms].[sp_GetSupervisorList] to select Zone and Ward details
CREATE OR ALTER PROCEDURE [dms].[sp_GetSupervisorList]
    @sSearchTerm NVARCHAR(100) = NULL,
    @iDepartmentId INT = NULL,
    @iCategoryId INT = NULL,
    @dtFromDate DATETIME2 = NULL,
    @dtToDate DATETIME2 = NULL,
    @iPageNumber INT = 1,
    @iPageSize INT = 20,
    @bPendingUploadOnly BIT = NULL,
    @iCreatedBy INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @iPageNumber = ISNULL(@iPageNumber, 1);
    SET @iPageSize = ISNULL(@iPageSize, 20);

    IF @iPageNumber < 1 SET @iPageNumber = 1;
    IF @iPageSize < 1 SET @iPageSize = 20;

    DECLARE @iOffset INT = (@iPageNumber - 1) * @iPageSize;

    SELECT
        COUNT(1) OVER() AS TotalCount,
        idx.[iDocIndexId],
        idx.[sFileNumber],
        idx.[sFileName],
        idx.[iYear],
        idx.[dtCreatedDate],
        idx.[iDepartmentId],
        d.[sDepartmentName],
        idx.[iCategoryId],
        c.[sCategoryName],
        idx.[iZoneId],
        z.[sZoneName],
        idx.[iWardId],
        w.[sWardName],
        idx.[dtDocReceivedDate],
        idx.[dtDocReturnDate],
        idx.[iCreatedBy],
        u.[sFullName] AS sCreatedByName,
        idx.[bIsActive],
        CASE WHEN EXISTS (
            SELECT 1 FROM [dms].[Documents] doc
            WHERE (doc.[iDocIndexId] = idx.[iDocIndexId] OR doc.[sFileNumber] = idx.[sFileNumber])
              AND doc.[bIsDeleted] = 0
              AND doc.[dFileSize] > 0
        ) THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS bHasDocument
    FROM [dms].[DocumentIndex] idx
    LEFT JOIN [master].[Department] d ON idx.[iDepartmentId] = d.[iDepartmentId]
    LEFT JOIN [master].[Category] c ON idx.[iCategoryId] = c.[iCategoryId]
    LEFT JOIN [master].[Zone] z ON idx.[iZoneId] = z.[iZoneId]
    LEFT JOIN [master].[Ward] w ON idx.[iWardId] = w.[iWardId]
    LEFT JOIN [master].[User] u ON idx.[iCreatedBy] = u.[iUserId]
    WHERE idx.[bIsActive] = 1
      AND (
            @sSearchTerm IS NULL
            OR LTRIM(RTRIM(@sSearchTerm)) = ''
            OR idx.[sFileNumber] LIKE '%' + @sSearchTerm + '%'
            OR idx.[sFileName] LIKE '%' + @sSearchTerm + '%'
          )
      AND (@iDepartmentId IS NULL OR idx.[iDepartmentId] = @iDepartmentId)
      AND (@iCategoryId IS NULL OR idx.[iCategoryId] = @iCategoryId)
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
