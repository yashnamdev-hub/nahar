-- ============================================================================
-- Migration: V074__fix_sp_reports_get_department_progress_zone.sql
-- Description:
--   Fixes [dms].[sp_Reports_GetDepartmentProgress] to:
--   1. Accept @iZoneId parameter and return ZoneName, ActiveMakers, ActiveCheckers
--      (preventing SqlException fallback in DocumentRepository).
--   2. Resolve Zone from Documents (d.iZoneId) with fallback to @iZoneId / dpt.iZoneId
--      instead of always using Department.iZoneId.
--   3. Fix TotalPages returning 1 when TotalFiles is 0 due to LEFT JOIN NULL rows.
--   4. Include Pending Metadata (iStatusId = 16) in Pending counts.
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dms].[sp_Reports_GetDepartmentProgress]
    @dtFromDate DATE = NULL,
    @dtToDate   DATE = NULL,
    @iZoneId    INT  = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        dpt.iDepartmentId AS DepartmentId,
        dpt.sDepartmentName AS DepartmentName,
        ISNULL(z.sZoneName, N'—') AS ZoneName,

        COUNT(d.iDocId) AS TotalFiles,
        ISNULL(SUM(CASE WHEN d.iDocId IS NOT NULL
                        THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))
                        ELSE 0 END), 0) AS TotalPages,

        COUNT(CASE WHEN d.iDocId IS NOT NULL
                    AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')
                      OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
                   THEN 1 END) AS ApprovedFiles,
        ISNULL(SUM(CASE WHEN d.iDocId IS NOT NULL
                         AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')
                           OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
                        THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))
                        ELSE 0 END), 0) AS ApprovedPages,

        COUNT(CASE WHEN d.iDocId IS NOT NULL
                    AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')
                      OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
                   THEN 1 END) AS RejectedFiles,
        ISNULL(SUM(CASE WHEN d.iDocId IS NOT NULL
                         AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected')
                           OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
                        THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))
                        ELSE 0 END), 0) AS RejectedPages,

        COUNT(CASE WHEN d.iDocId IS NOT NULL
                    AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata')
                      OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata')
                      OR d.iStatusId IN (16, 20, 21))
                   THEN 1 END) AS PendingFiles,
        ISNULL(SUM(CASE WHEN d.iDocId IS NOT NULL
                         AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata')
                           OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review', 'Pending Metadata')
                           OR d.iStatusId IN (16, 20, 21))
                        THEN ISNULL(d.iTotalPages, ISNULL(d.iScannedPageCount, 1))
                        ELSE 0 END), 0) AS PendingPages,

        ISNULL((
            SELECT COUNT(*)
            FROM [master].[User] u
            WHERE u.iDepartmentId = dpt.iDepartmentId
              AND u.bIsActive = 1
              AND (u.iRoleId IN (7, 4) OR u.sUserName LIKE '%maker%')
        ), 0) AS ActiveMakers,

        ISNULL((
            SELECT COUNT(*)
            FROM [master].[User] u
            WHERE u.iDepartmentId = dpt.iDepartmentId
              AND u.bIsActive = 1
              AND (u.iRoleId IN (8, 5) OR u.sUserName LIKE '%checker%')
        ), 0) AS ActiveCheckers,

        CAST(CASE WHEN COUNT(d.iDocId) > 0
                  THEN (CAST(COUNT(CASE WHEN d.iDocId IS NOT NULL
                                          AND (s.sStatus IN ('Approved', 'Pending Department Check', 'Under Department Review')
                                            OR d.sDigitizationStatus IN ('Approved', 'Pending Department Check', 'Under Department Review'))
                                         THEN 1 END) AS DECIMAL(10, 2)) / COUNT(d.iDocId)) * 100.0
                  ELSE 0.0 END AS DECIMAL(5, 2)) AS CompletionRate

    FROM [master].[Department] dpt
    LEFT JOIN [dms].[Documents] d
        ON dpt.iDepartmentId = d.iDepartmentId
        AND d.bIsActive = 1
        AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        AND (@dtFromDate IS NULL OR d.dtCreatedDate >= CAST(@dtFromDate AS DATETIMEOFFSET))
        AND (@dtToDate IS NULL OR d.dtCreatedDate < CAST(DATEADD(DAY, 1, @dtToDate) AS DATETIMEOFFSET))
        AND (@iZoneId IS NULL OR d.iZoneId = @iZoneId)
    LEFT JOIN [master].[Zone] z
        ON COALESCE(d.iZoneId, @iZoneId, dpt.iZoneId) = z.iZoneId
    LEFT JOIN [master].[Status] s
        ON d.iStatusId = s.iStatusId
    WHERE (dpt.bIsActive = 1 OR dpt.bIsActive IS NULL)
    GROUP BY dpt.iDepartmentId, dpt.sDepartmentName, z.sZoneName
    ORDER BY TotalFiles DESC, dpt.sDepartmentName ASC, z.sZoneName ASC;
END;
GO
