-- ============================================================================
-- Migration: V044__add_page_counts_to_maker_and_checker_dashboard_counts.sql
-- Description: Update [dms].[sp_MakerGetDashboardCounts] and 
--              [dms].[sp_AgencyChecker_GetDashboardCounts] to support date filters
--              (@dtFromDate, @dtToDate) and project accurate page counts
--              (Total Pages, Today's Pages, QC Pages, Approved Pages)
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. [dms].[sp_MakerGetDashboardCounts]
CREATE OR ALTER PROCEDURE [dms].[sp_MakerGetDashboardCounts]
    @iMakerUserId INT = NULL,
    @dtFromDate DATE = NULL,
    @dtToDate DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TodayStart DATETIMEOFFSET =
        CAST(CAST(SYSDATETIMEOFFSET() AS DATE) AS DATETIMEOFFSET);

    SELECT
        -- 1. My Total Uploaded Files
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS MyTotalUploaded,

        -- 2. Uploaded By Me Today Files
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND d.dtCreatedDate >= @TodayStart
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS UploadedByMeToday,

        -- 3. My Total Scanned Pages
        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[Documents] d
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS MyTotalPages,

        -- 4. My Scanned Pages Today
        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[Documents] d
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND d.dtCreatedDate >= @TodayStart
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS MyPagesToday,

        -- 5. Total Uploaded All Makers (Files)
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            WHERE d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS TotalUploadedAllMakers,

        -- 6. Total Pages All Makers
        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[Documents] d
            WHERE d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS TotalPagesAllMakers,

        -- 7. Pending At Checker (Files)
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (
                    s.sStatus IN ('Pending Agency Check', 'Under Agency Review')
                    OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review')
                    OR d.iStatusId IN (20, 21)
                  )
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS PendingAtChecker,

        -- 8. Pending Pages At Checker
        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (
                    s.sStatus IN ('Pending Agency Check', 'Under Agency Review')
                    OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review')
                    OR d.iStatusId IN (20, 21)
                  )
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS PendingPagesAtChecker,

        -- 9. Approved Count (Files)
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (s.sStatus IN ('Pending Department Check', 'Approved', 'Under Department Review') OR d.sDigitizationStatus IN ('Pending Department Check', 'Approved', 'Under Department Review'))
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS ApprovedCount,

        -- 10. Approved Pages
        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (s.sStatus IN ('Pending Department Check', 'Approved', 'Under Department Review') OR d.sDigitizationStatus IN ('Pending Department Check', 'Approved', 'Under Department Review'))
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS ApprovedPages,

        -- 11. Rejected Count (Files)
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS RejectedCount,

        -- 12. Rejected Pages
        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS RejectedPages

    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
END;
GO

-- 2. [dms].[sp_AgencyChecker_GetDashboardCounts]
CREATE OR ALTER PROCEDURE [dms].[sp_AgencyChecker_GetDashboardCounts]
    @iCheckerUserId INT = NULL,
    @dtFromDate DATE = NULL,
    @dtToDate DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TodayStart DATETIMEOFFSET =
        CAST(CAST(SYSDATETIMEOFFSET() AS DATE) AS DATETIMEOFFSET);

    SELECT
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s
                ON d.iStatusId = s.iStatusId
            WHERE (s.sStatus = 'Pending Agency Check' OR d.sDigitizationStatus = 'Pending Agency Check' OR d.iStatusId = 20)
              AND d.iAssignedCheckerId IS NULL
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS PendingCount,

        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s
                ON d.iStatusId = s.iStatusId
            WHERE (s.sStatus = 'Pending Agency Check' OR d.sDigitizationStatus = 'Pending Agency Check' OR d.iStatusId = 20)
              AND d.iAssignedCheckerId IS NULL
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS PendingPages,

        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s
                ON d.iStatusId = s.iStatusId
            WHERE (@iCheckerUserId IS NOT NULL AND d.iAssignedCheckerId = @iCheckerUserId)
              AND (d.sDigitizationStatus = 'Under Agency Review' OR d.iStatusId = 21 OR s.sStatusCode = 'UNDER_AGENCY_REVIEW')
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS MyBucketCount,

        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s
                ON d.iStatusId = s.iStatusId
            WHERE (@iCheckerUserId IS NOT NULL AND d.iAssignedCheckerId = @iCheckerUserId)
              AND (d.sDigitizationStatus = 'Under Agency Review' OR d.iStatusId = 21 OR s.sStatusCode = 'UNDER_AGENCY_REVIEW')
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
              AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
              AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        ) AS MyBucketPages,

        (
            SELECT COUNT(*)
            FROM [dms].[AgencyCheckerReviews] r
            WHERE r.sDecision = 'approve'
              AND r.dtReviewedAt >= @TodayStart
              AND (
                    @iCheckerUserId IS NULL
                    OR r.iCheckerUserId = @iCheckerUserId
                  )
        ) AS ApprovedTodayCount,

        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[AgencyCheckerReviews] r
            INNER JOIN [dms].[Documents] d ON r.iDocId = d.iDocId
            WHERE r.sDecision = 'approve'
              AND r.dtReviewedAt >= @TodayStart
              AND (
                    @iCheckerUserId IS NULL
                    OR r.iCheckerUserId = @iCheckerUserId
                  )
        ) AS ApprovedTodayPages,

        (
            SELECT COUNT(*)
            FROM [dms].[AgencyCheckerReviews] r
            WHERE r.sDecision = 'reject'
              AND r.dtReviewedAt >= @TodayStart
              AND (
                    @iCheckerUserId IS NULL
                    OR r.iCheckerUserId = @iCheckerUserId
                  )
        ) AS RejectedTodayCount,

        (
            SELECT ISNULL(SUM(ISNULL(d.[iTotalPages], ISNULL(d.[iScannedPageCount], 1))), 0)
            FROM [dms].[AgencyCheckerReviews] r
            INNER JOIN [dms].[Documents] d ON r.iDocId = d.iDocId
            WHERE r.sDecision = 'reject'
              AND r.dtReviewedAt >= @TodayStart
              AND (
                    @iCheckerUserId IS NULL
                    OR r.iCheckerUserId = @iCheckerUserId
                  )
        ) AS RejectedTodayPages

    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
END;
GO
