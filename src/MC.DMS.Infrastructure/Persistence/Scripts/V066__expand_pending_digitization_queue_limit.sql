-- ============================================================================
-- Migration: V066__expand_pending_digitization_queue_limit.sql
-- Description:
--   Verifies and ensures [dms].[sp_GetDocumentRegister] supports flexible
--   paging for Dynamic Metadata Entry & Review queue.
--   Note: The previous 50-item limitation was caused by the frontend hardcoding
--   pageSize: 50 without pagination controls. The frontend has now been upgraded
--   with full pagination (25, 50, 100, 200 rows per page) and real-time total count.
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dms].[sp_GetDocumentRegister]
(
    @iUserId              INT = NULL,
    @sSearch              NVARCHAR(200) = NULL,
    @iCategoryId          INT = NULL,
    @iStatusId            INT = NULL,
    @sDigitizationStatus  NVARCHAR(100) = NULL,
    @ZoneId               INT = NULL,
    @DepartmentId         INT = NULL,
    @WardId               INT = NULL,
    @PageNumber           INT = 1,
    @PageSize             INT = 100,
    @FromDate             DATE = NULL,
    @ToDate               DATE = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Safety caps for pagination parameters
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize < 1 SET @PageSize = 50;
    IF @PageSize > 1000 SET @PageSize = 1000;

    SELECT
        COUNT(*) OVER() AS TotalCount,
        d.iDocId,
        d.sDocTitle,
        d.sDocTitlePa,
        d.sFileName,
        d.sOriginalFileName,
        d.sFileNumber,
        d.sFileExtension,
        d.dFileSize,
        d.sFilePath,
        d.dtCreatedDate,
        ISNULL(d.sDigitizationStatus, ISNULL(s.sStatus, 'Pending Metadata')) AS sDigitizationStatus,
        ISNULL(s.sStatus, ISNULL(d.sDigitizationStatus, 'Pending')) AS sStatus,
        c.sCategoryName,
        u.sFullName AS sUploaderName,
        d.iUploadedBy,
        ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1)) AS [iTotalPages],
        ISNULL(d.[iProcessedPages], ISNULL(d.[iScannedPageCount], 1)) AS [iProcessedPages],
        ISNULL(d.[iScannedPageCount], ISNULL(d.[iTotalPages], 1)) AS [iScannedPageCount]
    FROM dms.Documents d WITH (NOLOCK)
    LEFT JOIN master.Status s WITH (NOLOCK)
        ON d.iStatusId = s.iStatusId
    LEFT JOIN master.Category c WITH (NOLOCK)
        ON d.iCategoryId = c.iCategoryId
    LEFT JOIN master.[User] u WITH (NOLOCK)
        ON d.iUploadedBy = u.iUserId
    WHERE
        d.bIsActive = 1
        AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        AND (@iUserId IS NULL OR d.iUploadedBy = @iUserId OR d.iCreatedBy = @iUserId)
        AND (@FromDate IS NULL OR d.dtCreatedDate >= CAST(@FromDate AS DATETIMEOFFSET))
        AND (@ToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @ToDate) AS DATETIMEOFFSET))
        AND (
            @sSearch IS NULL
            OR d.sDocTitle LIKE '%' + @sSearch + '%'
            OR d.sFileName LIKE '%' + @sSearch + '%'
            OR d.sOriginalFileName LIKE '%' + @sSearch + '%'
            OR d.sFileNumber LIKE '%' + @sSearch + '%'
        )
        AND (@iCategoryId IS NULL OR d.iCategoryId = @iCategoryId)
        AND (@iStatusId IS NULL OR d.iStatusId = @iStatusId)
        AND (
            @sDigitizationStatus IS NULL
            OR d.sDigitizationStatus = @sDigitizationStatus
            OR s.sStatus = @sDigitizationStatus
            OR (@sDigitizationStatus = 'Pending Metadata' AND (d.sDigitizationStatus = 'Pending Metadata' OR d.sDigitizationStatus IS NULL))
        )
        AND (@ZoneId IS NULL OR d.iZoneId = @ZoneId)
        AND (@DepartmentId IS NULL OR d.iDepartmentId = @DepartmentId)
        AND (@WardId IS NULL OR d.iWardId = @WardId)
    ORDER BY d.dtCreatedDate DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO
