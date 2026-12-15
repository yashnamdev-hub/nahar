-- ============================================================================
-- Migration: V047__update_supervisor_user_scoping.sql
-- Description: 
-- 1. Enhance [dms].[sp_GetSupervisorDashboardCounts] to return both global counts
--    and user-specific counts (MyTotalIndexes, MyTodayIndexes, MyReturnedCount, MyPendingReturnCount)
--    based on the calling supervisor's @iId (@iUserId).
-- 2. Enhance [dms].[sp_GetSupervisorList] with @iCreatedBy parameter for user-specific
--    document intake filtering.
-- 3. Enhance [dms].[sp_DocumentIndex_UpdateReturnDate] with supervisor ownership validation.
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. [dms].[sp_GetSupervisorDashboardCounts]
ALTER PROCEDURE [dms].[sp_GetSupervisorDashboardCounts]
    @iId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TodayStart DATETIME2 = CAST(CAST(GETDATE() AS DATE) AS DATETIME2);

    SELECT
        COUNT(*) AS TotalIndexes,
        ISNULL(SUM(CASE WHEN [dtCreatedDate] >= @TodayStart THEN 1 ELSE 0 END), 0) AS TodayIndexes,
        ISNULL(SUM(CASE WHEN [dtDocReturnDate] IS NOT NULL THEN 1 ELSE 0 END), 0) AS ReturnedCount,
        ISNULL(SUM(CASE WHEN [dtDocReturnDate] IS NULL THEN 1 ELSE 0 END), 0) AS PendingReturnCount,
        -- User-scoped counts (Files received by @iId)
        ISNULL(SUM(CASE WHEN @iId IS NOT NULL AND [iCreatedBy] = @iId THEN 1 ELSE 0 END), 0) AS MyTotalIndexes,
        ISNULL(SUM(CASE WHEN @iId IS NOT NULL AND [iCreatedBy] = @iId AND [dtCreatedDate] >= @TodayStart THEN 1 ELSE 0 END), 0) AS MyTodayIndexes,
        ISNULL(SUM(CASE WHEN @iId IS NOT NULL AND [iCreatedBy] = @iId AND [dtDocReturnDate] IS NOT NULL THEN 1 ELSE 0 END), 0) AS MyReturnedCount,
        ISNULL(SUM(CASE WHEN @iId IS NOT NULL AND [iCreatedBy] = @iId AND [dtDocReturnDate] IS NULL THEN 1 ELSE 0 END), 0) AS MyPendingReturnCount
    FROM [dms].[DocumentIndex]
    WHERE [bIsActive] = 1;
END;
GO

-- 2. [dms].[sp_GetSupervisorList]
ALTER PROCEDURE [dms].[sp_GetSupervisorList]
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
END;
GO

-- 3. [dms].[sp_DocumentIndex_UpdateReturnDate]
ALTER PROCEDURE [dms].[sp_DocumentIndex_UpdateReturnDate]
    @iDocIndexId     INT,
    @dtDocReturnDate DATETIMEOFFSET,
    @iUpdatedBy      INT,
    @bIsSuperAdmin   BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[DocumentIndex]
    SET
        [dtDocReturnDate] = @dtDocReturnDate,
        [iUpdatedBy]      = @iUpdatedBy,
        [dtUpdatedDate]   = SYSDATETIMEOFFSET()
    WHERE [iDocIndexId] = @iDocIndexId
      AND [bIsActive]   = 1
      AND (@bIsSuperAdmin = 1 OR [iCreatedBy] = @iUpdatedBy);

    SELECT @@ROWCOUNT AS RowsAffected;
END;
GO
