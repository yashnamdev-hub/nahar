-- ============================================================================
-- Migration: V046__add_date_filter_to_supervisor_list.sql
-- Description: Update [dms].[sp_GetSupervisorList] to filter by intake date
--              (@dtFromDate and @dtToDate on dtDocReceivedDate / dtCreatedDate).
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

ALTER PROCEDURE [dms].[sp_GetSupervisorList]
    @sSearchTerm NVARCHAR(100) = NULL,
    @iDepartmentId INT = NULL,
    @iCategoryId INT = NULL,
    @dtFromDate DATETIME2 = NULL,
    @dtToDate DATETIME2 = NULL,
    @iPageNumber INT = 1,
    @iPageSize INT = 20,
    @bPendingUploadOnly BIT = NULL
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
