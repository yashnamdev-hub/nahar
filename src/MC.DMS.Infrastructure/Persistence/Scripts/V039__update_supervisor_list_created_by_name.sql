-- ============================================================================
-- Migration: V039__update_supervisor_list_created_by_name.sql
-- Description: Update [dms].[sp_GetSupervisorList] to join [master].[User]
--              and output sCreatedByName for the Indexed Records Registry.
-- ============================================================================

SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

ALTER PROCEDURE [dms].[sp_GetSupervisorList]
    @sSearchTerm NVARCHAR(100) = NULL,
    @iDepartmentId INT = NULL,
    @iCategoryId INT = NULL,
    @dtFromDate DATETIME2 = NULL,
    @dtToDate DATETIME2 = NULL,
    @iPageNumber INT = 1,
    @iPageSize INT = 20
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
        idx.[bIsActive]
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
      AND (@dtFromDate IS NULL OR idx.[dtCreatedDate] >= @dtFromDate)
      AND (@dtToDate IS NULL OR idx.[dtCreatedDate] <= @dtToDate)
    ORDER BY idx.[dtCreatedDate] DESC
    OFFSET @iOffset ROWS
    FETCH NEXT @iPageSize ROWS ONLY;
END;
GO
