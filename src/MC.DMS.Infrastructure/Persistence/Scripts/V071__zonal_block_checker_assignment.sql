-- ============================================================================
-- V071: Zonal Block-to-Checker Assignment & Auto-Visibility Workflow
-- ============================================================================
-- Flow:
--   1. Each Zone (A, B, C, D) has a Zone Admin (Department Admin, iRoleId = 2).
--   2. Zone Admin assigns unique Blocks (master.Ward) to unique Department Checkers
--      (master.User with iRoleId = 5). One Checker can hold 1 or many Blocks;
--      each active Block belongs to at most 1 active Checker.
--   3. Documents entering Department Check automatically appear in the queue of
--      whichever Checker owns the document's Block (d.iWardId), across all
--      Departments / Branches and Categories.
--   4. Checkers can filter their queue by Department/Branch, Category, Block, and
--      search text, and select & validate documents.
--   5. Any pending document missing iWardId (unmapped block) is surfaced to the
--      Zone Admin for Block backfill, after which it auto-routes immediately.
-- ============================================================================

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ----------------------------------------------------------------------------
-- 1. Mapping Table: [master].[CheckerBlockAssignment]
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[master].[CheckerBlockAssignment]', N'U') IS NULL
BEGIN
    CREATE TABLE [master].[CheckerBlockAssignment]
    (
        [iAssignmentId]      INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_CheckerBlockAssignment] PRIMARY KEY,
        [iZoneId]            INT NOT NULL,
        [iWardId]            INT NOT NULL,
        [iCheckerUserId]     INT NOT NULL,
        [iAssignedByAdminId] INT NULL,
        [bIsActive]          BIT NOT NULL CONSTRAINT [DF_CheckerBlockAssignment_bIsActive] DEFAULT ((1)),
        [dtAssignedAt]       DATETIMEOFFSET(7) NOT NULL CONSTRAINT [DF_CheckerBlockAssignment_dtAssignedAt] DEFAULT (SYSDATETIMEOFFSET()),
        [dtUpdatedAt]        DATETIMEOFFSET(7) NOT NULL CONSTRAINT [DF_CheckerBlockAssignment_dtUpdatedAt] DEFAULT (SYSDATETIMEOFFSET())
    );
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UX_CheckerBlockAssignment_ActiveWard'
      AND object_id = OBJECT_ID(N'[master].[CheckerBlockAssignment]')
)
BEGIN
    -- Enforce 1 active Checker per Block (unique block -> unique checker)
    CREATE UNIQUE NONCLUSTERED INDEX [UX_CheckerBlockAssignment_ActiveWard]
    ON [master].[CheckerBlockAssignment] ([iWardId])
    WHERE ([bIsActive] = 1);
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_CheckerBlockAssignment_CheckerActive'
      AND object_id = OBJECT_ID(N'[master].[CheckerBlockAssignment]')
)
BEGIN
    CREATE NONCLUSTERED INDEX [IX_CheckerBlockAssignment_CheckerActive]
    ON [master].[CheckerBlockAssignment] ([iCheckerUserId], [bIsActive])
    INCLUDE ([iWardId], [iZoneId]);
END
GO

-- ----------------------------------------------------------------------------
-- 2. [dms].[sp_DeptAdmin_GetZoneBlocksWithAssignments]
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptAdmin_GetZoneBlocksWithAssignments]
    @iZoneId      INT = NULL,
    @iAdminUserId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @EffectiveZoneId INT = @iZoneId;
    IF @EffectiveZoneId IS NULL AND @iAdminUserId IS NOT NULL
    BEGIN
        SELECT @EffectiveZoneId = u.[iZoneId]
        FROM [master].[User] u
        WHERE u.[iUserId] = @iAdminUserId
          AND u.[iRoleId] = 2;
    END

    SELECT
        w.[iWardId]        AS wardId,
        CASE
            WHEN w.[sWardName] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS
                THEN REPLACE(w.[sWardName], N'Ward', N'Block')
            ELSE w.[sWardName]
        END                AS wardName,
        w.[iWardNumber]    AS wardNumber,
        z.[iZoneId]        AS zoneId,
        z.[sZoneName]      AS zoneName,
        cba.[iCheckerUserId] AS assignedCheckerId,
        u.[sFullName]      AS assignedCheckerName,
        u.[sEmail]         AS assignedCheckerEmail,
        cba.[dtAssignedAt] AS assignedAt,
        ISNULL(docStats.[PendingCount], 0) AS pendingDocumentCount
    FROM [master].[Ward] w
    INNER JOIN [master].[Zone] z
        ON w.[iZoneId] = z.[iZoneId]
    LEFT JOIN [master].[CheckerBlockAssignment] cba
        ON w.[iWardId] = cba.[iWardId]
       AND cba.[bIsActive] = 1
    LEFT JOIN [master].[User] u
        ON cba.[iCheckerUserId] = u.[iUserId]
       AND u.[bIsActive] = 1
    OUTER APPLY (
        SELECT COUNT(*) AS PendingCount
        FROM [dms].[Documents] d
        LEFT JOIN [master].[Status] st ON d.[iStatusId] = st.[iStatusId]
        WHERE d.[iWardId] = w.[iWardId]
          AND (d.[bIsDeleted] = 0 OR d.[bIsDeleted] IS NULL)
          AND d.[bIsActive] = 1
          AND (
              d.[sDigitizationStatus] IN (N'Pending Department Check', N'Under Department Review')
              OR d.[iStatusId] IN (22, 23)
              OR st.[sStatusCode] IN (N'PENDING_DEPT_CHECK', N'UNDER_DEPT_REVIEW')
          )
    ) docStats
    WHERE w.[bIsActive] = 1
      AND z.[bIsActive] = 1
      AND (@EffectiveZoneId IS NULL OR w.[iZoneId] = @EffectiveZoneId)
    ORDER BY z.[iZoneId], w.[iWardNumber], w.[sWardName];
END;
GO

-- ----------------------------------------------------------------------------
-- 3. [dms].[sp_DeptAdmin_GetDepartmentCheckers]
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptAdmin_GetDepartmentCheckers]
    @iDepartmentId INT = NULL,
    @iZoneId       INT = NULL,
    @iAdminUserId  INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @EffectiveZoneId INT = @iZoneId;
    IF @EffectiveZoneId IS NULL AND @iAdminUserId IS NOT NULL
    BEGIN
        SELECT @EffectiveZoneId = u.[iZoneId]
        FROM [master].[User] u
        WHERE u.[iUserId] = @iAdminUserId
          AND u.[iRoleId] = 2;
    END

    SELECT
        u.[iUserId]    AS id,
        u.[sFullName]  AS fullName,
        u.[sEmail]     AS email,
        r.[sRoleName]  AS roleName,
        d.[sDepartmentName] AS departmentName,
        u.[iZoneId]    AS zoneId,
        z.[sZoneName]  AS zoneName,
        ISNULL(blk.[BlockCount], 0) AS assignedBlockCount,
        blk.[BlockNames] AS assignedBlockNames
    FROM [master].[User] u
    INNER JOIN [master].[Role] r
        ON u.[iRoleId] = r.[iRoleId]
    LEFT JOIN [master].[Department] d
        ON u.[iDepartmentId] = d.[iDepartmentId]
    LEFT JOIN [master].[Zone] z
        ON u.[iZoneId] = z.[iZoneId]
    OUTER APPLY (
        SELECT
            COUNT(*) AS BlockCount,
            STRING_AGG(
                CASE
                    WHEN w.[sWardName] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS
                        THEN REPLACE(w.[sWardName], N'Ward', N'Block')
                    ELSE w.[sWardName]
                END,
                N', '
            ) WITHIN GROUP (ORDER BY w.[iWardNumber], w.[sWardName]) AS BlockNames
        FROM [master].[CheckerBlockAssignment] cba
        INNER JOIN [master].[Ward] w ON cba.[iWardId] = w.[iWardId]
        WHERE cba.[iCheckerUserId] = u.[iUserId]
          AND cba.[bIsActive] = 1
          AND w.[bIsActive] = 1
          AND (@EffectiveZoneId IS NULL OR cba.[iZoneId] = @EffectiveZoneId)
    ) blk
    WHERE (r.[sRoleName] LIKE N'%Department Checker%' OR u.[iRoleId] = 5)
      AND u.[bIsActive] = 1
      AND (@iDepartmentId IS NULL OR u.[iDepartmentId] = @iDepartmentId)
      AND (@EffectiveZoneId IS NULL OR u.[iZoneId] = @EffectiveZoneId)
    ORDER BY u.[sFullName];
END;
GO

-- ----------------------------------------------------------------------------
-- 4. [dms].[sp_DeptAdmin_AssignBlocksToChecker]
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptAdmin_AssignBlocksToChecker]
    @iCheckerUserId       INT,
    @sWardIdsCsv          NVARCHAR(MAX) = NULL,
    @iAdminUserId         INT,
    @iZoneId              INT = NULL,
    @bReplaceCheckerBlocks BIT = 1
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @EffectiveZoneId INT = @iZoneId;
    IF @EffectiveZoneId IS NULL AND @iAdminUserId IS NOT NULL
    BEGIN
        SELECT @EffectiveZoneId = u.[iZoneId]
        FROM [master].[User] u
        WHERE u.[iUserId] = @iAdminUserId
          AND u.[iRoleId] = 2;
    END

    -- Verify target user is an active Department Checker
    DECLARE @CheckerZoneId INT;
    SELECT @CheckerZoneId = u.[iZoneId]
    FROM [master].[User] u
    INNER JOIN [master].[Role] r ON u.[iRoleId] = r.[iRoleId]
    WHERE u.[iUserId] = @iCheckerUserId
      AND u.[bIsActive] = 1
      AND (u.[iRoleId] = 5 OR r.[sRoleName] LIKE N'%Department Checker%');

    IF @@ROWCOUNT = 0
    BEGIN
        THROW 50010, 'Selected user is not an active Department Checker.', 1;
    END

    IF @EffectiveZoneId IS NOT NULL AND @CheckerZoneId IS NOT NULL AND @CheckerZoneId <> @EffectiveZoneId
    BEGIN
        THROW 50011, 'Cannot assign blocks from your Zone to a Department Checker belonging to another Zone.', 1;
    END

    DECLARE @SelectedWards TABLE (
        [iWardId] INT NOT NULL PRIMARY KEY,
        [iZoneId] INT NOT NULL
    );

    IF NULLIF(LTRIM(RTRIM(@sWardIdsCsv)), N'') IS NOT NULL
    BEGIN
        INSERT INTO @SelectedWards ([iWardId], [iZoneId])
        SELECT DISTINCT w.[iWardId], w.[iZoneId]
        FROM STRING_SPLIT(@sWardIdsCsv, N',') s
        INNER JOIN [master].[Ward] w
            ON w.[iWardId] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
        WHERE w.[bIsActive] = 1;

        -- Validate no invalid Ward IDs or out-of-zone Wards were submitted
        IF EXISTS (
            SELECT 1
            FROM STRING_SPLIT(@sWardIdsCsv, N',') s
            WHERE TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT) IS NOT NULL
              AND NOT EXISTS (
                  SELECT 1 FROM @SelectedWards sw
                  WHERE sw.[iWardId] = TRY_CAST(LTRIM(RTRIM(s.[value])) AS INT)
              )
        )
        BEGIN
            THROW 50012, 'One or more selected Blocks do not exist or are inactive.', 1;
        END

        IF @EffectiveZoneId IS NOT NULL AND EXISTS (
            SELECT 1 FROM @SelectedWards WHERE [iZoneId] <> @EffectiveZoneId
        )
        BEGIN
            THROW 50013, 'One or more selected Blocks do not belong to your Zone.', 1;
        END
    END

    BEGIN TRANSACTION;

    -- A. If replacing full block list for this checker, deactivate blocks removed from selection
    IF @bReplaceCheckerBlocks = 1
    BEGIN
        UPDATE cba
        SET cba.[bIsActive]         = 0,
            cba.[iAssignedByAdminId] = @iAdminUserId,
            cba.[dtUpdatedAt]       = SYSDATETIMEOFFSET()
        FROM [master].[CheckerBlockAssignment] cba
        WHERE cba.[iCheckerUserId] = @iCheckerUserId
          AND cba.[bIsActive] = 1
          AND (@EffectiveZoneId IS NULL OR cba.[iZoneId] = @EffectiveZoneId)
          AND NOT EXISTS (
              SELECT 1 FROM @SelectedWards sw WHERE sw.[iWardId] = cba.[iWardId]
          );
    END

    -- B. Enforce Unique Block -> Unique Checker: deactivate prior owner on selected blocks
    UPDATE cba
    SET cba.[bIsActive]          = 0,
        cba.[iAssignedByAdminId] = @iAdminUserId,
        cba.[dtUpdatedAt]        = SYSDATETIMEOFFSET()
    FROM [master].[CheckerBlockAssignment] cba
    INNER JOIN @SelectedWards sw ON cba.[iWardId] = sw.[iWardId]
    WHERE cba.[bIsActive] = 1
      AND cba.[iCheckerUserId] <> @iCheckerUserId;

    -- C. Insert new active assignments for selected blocks not already actively assigned to this checker
    INSERT INTO [master].[CheckerBlockAssignment]
        ([iZoneId], [iWardId], [iCheckerUserId], [iAssignedByAdminId], [bIsActive], [dtAssignedAt], [dtUpdatedAt])
    SELECT
        sw.[iZoneId],
        sw.[iWardId],
        @iCheckerUserId,
        @iAdminUserId,
        1,
        SYSDATETIMEOFFSET(),
        SYSDATETIMEOFFSET()
    FROM @SelectedWards sw
    WHERE NOT EXISTS (
        SELECT 1
        FROM [master].[CheckerBlockAssignment] cba
        WHERE cba.[iWardId] = sw.[iWardId]
          AND cba.[iCheckerUserId] = @iCheckerUserId
          AND cba.[bIsActive] = 1
    );

    COMMIT TRANSACTION;

    SELECT COUNT(*) AS AssignedCount FROM @SelectedWards;
END;
GO

-- ----------------------------------------------------------------------------
-- 5. [dms].[sp_DeptAdmin_UnassignBlock]
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptAdmin_UnassignBlock]
    @iWardId      INT,
    @iAdminUserId INT,
    @iZoneId      INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @EffectiveZoneId INT = @iZoneId;
    IF @EffectiveZoneId IS NULL AND @iAdminUserId IS NOT NULL
    BEGIN
        SELECT @EffectiveZoneId = u.[iZoneId]
        FROM [master].[User] u
        WHERE u.[iUserId] = @iAdminUserId
          AND u.[iRoleId] = 2;
    END

    IF @EffectiveZoneId IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM [master].[Ward] WHERE [iWardId] = @iWardId AND [iZoneId] = @EffectiveZoneId
    )
    BEGIN
        THROW 50014, 'Block does not belong to your Zone.', 1;
    END

    UPDATE [master].[CheckerBlockAssignment]
    SET [bIsActive]          = 0,
        [iAssignedByAdminId] = @iAdminUserId,
        [dtUpdatedAt]        = SYSDATETIMEOFFSET()
    WHERE [iWardId] = @iWardId
      AND [bIsActive] = 1;

    SELECT @@ROWCOUNT AS RowsAffected;
END;
GO

-- ----------------------------------------------------------------------------
-- 6. [dms].[sp_DeptAdmin_GetPendingQueuePaged] (Upgraded with Zone/Block/Unmapped)
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptAdmin_GetPendingQueuePaged]
    @iPage             INT = 1,
    @iPageSize         INT = 20,
    @iDepartmentId     INT = NULL,
    @sSearchText       NVARCHAR(200) = NULL,
    @iZoneId           INT = NULL,
    @iCategoryId       INT = NULL,
    @iWardId           INT = NULL,
    @bOnlyUnmappedBlock BIT = 0,
    @iAdminUserId      INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @EffectiveZoneId INT = @iZoneId;
    IF @EffectiveZoneId IS NULL AND @iAdminUserId IS NOT NULL
    BEGIN
        SELECT @EffectiveZoneId = u.[iZoneId]
        FROM [master].[User] u
        WHERE u.[iUserId] = @iAdminUserId
          AND u.[iRoleId] = 2;
    END

    DECLARE @Offset INT = (@iPage - 1) * @iPageSize;

    SELECT
        d.[iDocId],
        d.[sDocTitle],
        d.[sFileName],
        d.[sFileNumber],
        d.[dFileSize],
        d.[sMimeType],
        d.[sFilePath],
        d.[iBatchId],
        b.[sBatchNumber],
        d.[iDepartmentId],
        dept.[sDepartmentName],
        d.[iCategoryId],
        cat.[sCategoryName],
        d.[iZoneId],
        z.[sZoneName],
        d.[iWardId],
        CASE
            WHEN w.[sWardName] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS
                THEN REPLACE(w.[sWardName], N'Ward', N'Block')
            ELSE w.[sWardName]
        END AS sBlockName,
        d.[iExpectedPageCount],
        d.[iScannedPageCount],
        d.[iStatusId],
        ISNULL(st.[sStatus], ISNULL(d.[sDigitizationStatus], N'Pending Department Check')) AS sStatus,
        COALESCE(cba.[iCheckerUserId], d.[iAssignedCheckerId]) AS iAssignedCheckerId,
        COALESCE(uBlockChecker.[sFullName], uAssigned.[sFullName]) AS sAssignedCheckerName,
        d.[dtClaimedAt],
        d.[iUploadedBy] AS iScannedByUserId,
        uScanned.[sFullName] AS sScannedByUserName,
        d.[dtCreatedDate] AS dtScannedAt,
        d.[dtUpdatedAt],
        COUNT(*) OVER() AS TotalCount
    FROM [dms].[Documents] d
    LEFT JOIN [dms].[DigitizationBatches] b
        ON d.[iBatchId] = b.[iBatchId]
    LEFT JOIN [master].[Department] dept
        ON d.[iDepartmentId] = dept.[iDepartmentId]
    LEFT JOIN [master].[Category] cat
        ON d.[iCategoryId] = cat.[iCategoryId]
    LEFT JOIN [master].[Zone] z
        ON d.[iZoneId] = z.[iZoneId]
    LEFT JOIN [master].[Ward] w
        ON d.[iWardId] = w.[iWardId]
    LEFT JOIN [master].[CheckerBlockAssignment] cba
        ON d.[iWardId] = cba.[iWardId]
       AND cba.[bIsActive] = 1
    LEFT JOIN [master].[User] uBlockChecker
        ON cba.[iCheckerUserId] = uBlockChecker.[iUserId]
    LEFT JOIN [master].[User] uScanned
        ON d.[iUploadedBy] = uScanned.[iUserId]
    LEFT JOIN [master].[User] uAssigned
        ON d.[iAssignedCheckerId] = uAssigned.[iUserId]
    LEFT JOIN [master].[Status] st
        ON d.[iStatusId] = st.[iStatusId]
    WHERE (
              d.[sDigitizationStatus] IN (N'Pending Department Check', N'Under Department Review')
              OR d.[iStatusId] IN (22, 23)
              OR st.[sStatusCode] IN (N'PENDING_DEPT_CHECK', N'UNDER_DEPT_REVIEW')
          )
      AND (d.[bIsDeleted] = 0 OR d.[bIsDeleted] IS NULL)
      AND d.[bIsActive] = 1
      AND (@iDepartmentId IS NULL OR d.[iDepartmentId] = @iDepartmentId)
      AND (@iCategoryId IS NULL OR d.[iCategoryId] = @iCategoryId)
      AND (@iWardId IS NULL OR d.[iWardId] = @iWardId)
      AND (
            @EffectiveZoneId IS NULL
            OR d.[iZoneId] = @EffectiveZoneId
            OR (@bOnlyUnmappedBlock = 1 AND d.[iZoneId] IS NULL)
          )
      AND (@bOnlyUnmappedBlock = 0 OR d.[iWardId] IS NULL)
      AND (
            @sSearchText IS NULL
            OR d.[sDocTitle] LIKE N'%' + @sSearchText + N'%'
            OR d.[sFileName] LIKE N'%' + @sSearchText + N'%'
            OR d.[sFileNumber] LIKE N'%' + @sSearchText + N'%'
            OR b.[sBatchNumber] LIKE N'%' + @sSearchText + N'%'
          )
    ORDER BY ISNULL(d.[dtUpdatedAt], d.[dtCreatedDate]) DESC
    OFFSET @Offset ROWS
    FETCH NEXT @iPageSize ROWS ONLY
    FOR JSON PATH;
END;
GO

-- ----------------------------------------------------------------------------
-- 7. [dms].[sp_DeptAdmin_BackfillDocumentBlock]
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptAdmin_BackfillDocumentBlock]
    @iDocId       INT,
    @iZoneId      INT,
    @iWardId      INT,
    @iAdminUserId INT,
    @iAdminZoneId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @EffectiveZoneId INT = @iAdminZoneId;
    IF @EffectiveZoneId IS NULL AND @iAdminUserId IS NOT NULL
    BEGIN
        SELECT @EffectiveZoneId = u.[iZoneId]
        FROM [master].[User] u
        WHERE u.[iUserId] = @iAdminUserId
          AND u.[iRoleId] = 2;
    END

    IF @EffectiveZoneId IS NOT NULL AND @iZoneId <> @EffectiveZoneId
    BEGIN
        THROW 50015, 'You can only assign documents to Blocks inside your own Zone.', 1;
    END

    DECLARE @ZoneName NVARCHAR(100), @BlockName NVARCHAR(100);
    SELECT
        @ZoneName = z.[sZoneName],
        @BlockName = CASE
            WHEN w.[sWardName] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS
                THEN REPLACE(w.[sWardName], N'Ward', N'Block')
            ELSE w.[sWardName]
        END
    FROM [master].[Ward] w
    INNER JOIN [master].[Zone] z ON w.[iZoneId] = z.[iZoneId]
    WHERE w.[iWardId] = @iWardId
      AND w.[iZoneId] = @iZoneId
      AND w.[bIsActive] = 1;

    IF @ZoneName IS NULL
    BEGIN
        THROW 50016, 'Selected Block does not belong to the selected Zone or is inactive.', 1;
    END

    BEGIN TRANSACTION;

    DECLARE @DocIndexId INT;
    DECLARE @BatchId INT;
    DECLARE @CurrentStatus NVARCHAR(100);

    SELECT
        @DocIndexId = d.[iDocIndexId],
        @BatchId = d.[iBatchId],
        @CurrentStatus = ISNULL(d.[sDigitizationStatus], N'Pending Department Check')
    FROM [dms].[Documents] d
    WHERE d.[iDocId] = @iDocId
      AND (d.[bIsDeleted] = 0 OR d.[bIsDeleted] IS NULL)
      AND d.[bIsActive] = 1;

    IF @@ROWCOUNT = 0
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50017, 'Document not found or deleted.', 1;
    END

    UPDATE [dms].[Documents]
    SET [iZoneId]     = @iZoneId,
        [iWardId]     = @iWardId,
        [iUpdatedBy]  = @iAdminUserId,
        [dtUpdatedAt] = SYSDATETIMEOFFSET()
    WHERE [iDocId] = @iDocId;

    IF @DocIndexId IS NOT NULL
    BEGIN
        UPDATE [dms].[DocumentIndex]
        SET [iZoneId] = CASE WHEN [iZoneId] IS NULL OR [iZoneId] = 0 THEN @iZoneId ELSE [iZoneId] END,
            [iWardId] = CASE WHEN [iWardId] IS NULL OR [iWardId] = 0 THEN @iWardId ELSE [iWardId] END
        WHERE [iDocIndexId] = @DocIndexId;
    END

    IF OBJECT_ID(N'[dms].[DigitizationStatusHistory]', N'U') IS NOT NULL
    BEGIN
        INSERT INTO [dms].[DigitizationStatusHistory] (
            iDocId, iBatchId, sPreviousStatus, sNewStatus, iActedByUserId, sRoleName, sRemarks, dtCreatedAt
        )
        VALUES (
            @iDocId,
            @BatchId,
            @CurrentStatus,
            @CurrentStatus,
            @iAdminUserId,
            N'Department Admin',
            N'Backfilled Zone/Block (' + @ZoneName + N' / ' + @BlockName + N') by Department Admin',
            SYSDATETIMEOFFSET()
        );
    END

    COMMIT TRANSACTION;
    SELECT 1 AS RowsAffected;
END;
GO

-- ----------------------------------------------------------------------------
-- 8. [dms].[sp_DeptChecker_GetMyAssignedBlocks]
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptChecker_GetMyAssignedBlocks]
    @iCheckerUserId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        w.[iWardId]     AS wardId,
        CASE
            WHEN w.[sWardName] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS
                THEN REPLACE(w.[sWardName], N'Ward', N'Block')
            ELSE w.[sWardName]
        END             AS wardName,
        w.[iWardNumber] AS wardNumber,
        z.[iZoneId]     AS zoneId,
        z.[sZoneName]   AS zoneName,
        cba.[dtAssignedAt] AS assignedAt,
        ISNULL(docStats.[PendingCount], 0) AS pendingDocumentCount
    FROM [master].[CheckerBlockAssignment] cba
    INNER JOIN [master].[Ward] w ON cba.[iWardId] = w.[iWardId]
    INNER JOIN [master].[Zone] z ON w.[iZoneId] = z.[iZoneId]
    OUTER APPLY (
        SELECT COUNT(*) AS PendingCount
        FROM [dms].[Documents] d
        LEFT JOIN [master].[Status] st ON d.[iStatusId] = st.[iStatusId]
        WHERE d.[iWardId] = w.[iWardId]
          AND (d.[bIsDeleted] = 0 OR d.[bIsDeleted] IS NULL)
          AND d.[bIsActive] = 1
          AND (
              d.[sDigitizationStatus] IN (N'Pending Department Check', N'Under Department Review')
              OR d.[iStatusId] IN (22, 23)
              OR st.[sStatusCode] IN (N'PENDING_DEPT_CHECK', N'UNDER_DEPT_REVIEW')
          )
    ) docStats
    WHERE cba.[iCheckerUserId] = @iCheckerUserId
      AND cba.[bIsActive] = 1
      AND w.[bIsActive] = 1
    ORDER BY z.[iZoneId], w.[iWardNumber], w.[sWardName];
END;
GO

-- ----------------------------------------------------------------------------
-- 9. [dms].[sp_DeptChecker_GetMyQueuePaged] (Block-Based Auto-Visibility)
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptChecker_GetMyQueuePaged]
    @iCheckerUserId INT,
    @iPage          INT           = 1,
    @iPageSize      INT           = 20,
    @sSearchText    NVARCHAR(200) = NULL,
    @iDepartmentId  INT           = NULL,
    @iCategoryId    INT           = NULL,
    @iWardId        INT           = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Offset INT = (@iPage - 1) * @iPageSize;

    SELECT
        d.[iDocId],
        d.[sDocTitle],
        d.[sFileName],
        d.[sFileNumber],
        d.[dFileSize],
        d.[sMimeType],
        d.[sFilePath],
        d.[iBatchId],
        b.[sBatchNumber],
        d.[iDepartmentId],
        dept.[sDepartmentName],
        d.[iCategoryId],
        cat.[sCategoryName],
        d.[iZoneId],
        z.[sZoneName],
        d.[iWardId],
        CASE
            WHEN w.[sWardName] LIKE N'%Ward%' COLLATE SQL_Latin1_General_CP1_CI_AS
                THEN REPLACE(w.[sWardName], N'Ward', N'Block')
            ELSE w.[sWardName]
        END AS sBlockName,
        d.[iExpectedPageCount],
        d.[iScannedPageCount],
        d.[iStatusId],
        ISNULL(st.[sStatus], ISNULL(d.[sDigitizationStatus], N'Pending Department Check')) AS sStatus,
        d.[iAssignedCheckerId],
        d.[dtClaimedAt],
        d.[iUploadedBy]    AS iScannedByUserId,
        uScanned.[sFullName] AS sScannedByUserName,
        d.[dtCreatedDate]  AS dtScannedAt,
        d.[dtUpdatedAt],
        COUNT(*) OVER ()   AS TotalCount
    FROM [dms].[Documents] d
    LEFT JOIN [dms].[DigitizationBatches] b
        ON d.[iBatchId] = b.[iBatchId]
    LEFT JOIN [master].[Department] dept
        ON d.[iDepartmentId] = dept.[iDepartmentId]
    LEFT JOIN [master].[Category] cat
        ON d.[iCategoryId] = cat.[iCategoryId]
    LEFT JOIN [master].[Zone] z
        ON d.[iZoneId] = z.[iZoneId]
    LEFT JOIN [master].[Ward] w
        ON d.[iWardId] = w.[iWardId]
    LEFT JOIN [master].[User] uScanned
        ON d.[iUploadedBy] = uScanned.[iUserId]
    LEFT JOIN [master].[Status] st
        ON d.[iStatusId] = st.[iStatusId]
    WHERE (
              (
                  (d.[sDigitizationStatus] = N'Pending Department Check' OR d.[iStatusId] = 22 OR st.[sStatusCode] = N'PENDING_DEPT_CHECK')
                  AND EXISTS (
                      SELECT 1
                      FROM [master].[CheckerBlockAssignment] cba
                      WHERE cba.[iCheckerUserId] = @iCheckerUserId
                        AND cba.[iWardId] = d.[iWardId]
                        AND cba.[bIsActive] = 1
                  )
              )
              OR
              (
                  (d.[sDigitizationStatus] = N'Under Department Review' OR d.[iStatusId] = 23 OR st.[sStatusCode] = N'UNDER_DEPT_REVIEW')
                  AND (
                      EXISTS (
                          SELECT 1
                          FROM [master].[CheckerBlockAssignment] cba
                          WHERE cba.[iCheckerUserId] = @iCheckerUserId
                            AND cba.[iWardId] = d.[iWardId]
                            AND cba.[bIsActive] = 1
                      )
                      OR d.[iAssignedCheckerId] = @iCheckerUserId
                  )
              )
          )
      AND (d.[bIsDeleted] = 0 OR d.[bIsDeleted] IS NULL)
      AND d.[bIsActive] = 1
      AND (@iDepartmentId IS NULL OR d.[iDepartmentId] = @iDepartmentId)
      AND (@iCategoryId IS NULL OR d.[iCategoryId] = @iCategoryId)
      AND (@iWardId IS NULL OR d.[iWardId] = @iWardId)
      AND (
            @sSearchText IS NULL
            OR d.[sDocTitle]   LIKE N'%' + @sSearchText + N'%'
            OR d.[sFileName]   LIKE N'%' + @sSearchText + N'%'
            OR d.[sFileNumber] LIKE N'%' + @sSearchText + N'%'
            OR b.[sBatchNumber] LIKE N'%' + @sSearchText + N'%'
          )
    ORDER BY COALESCE(d.[dtClaimedAt], d.[dtQcSubmittedAt], d.[dtUpdatedAt], d.[dtCreatedDate]) DESC
    OFFSET @Offset ROWS
    FETCH NEXT @iPageSize ROWS ONLY
    FOR JSON PATH;
END;
GO

-- ----------------------------------------------------------------------------
-- 10. [dms].[sp_DeptChecker_ReviewDocument] (Verify Block Ownership or Direct Assignment)
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [dms].[sp_DeptChecker_ReviewDocument]
    @iDocId         INT,
    @iCheckerUserId INT,
    @sAction        NVARCHAR(20),   -- 'Approve' | 'Reject' | 'SendBack'
    @sRemarks       NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;

    BEGIN TRY
        IF @sAction NOT IN ('Approve', 'Reject', 'SendBack')
        BEGIN
            RAISERROR('Invalid action. Must be Approve, Reject, or SendBack.', 16, 1);
            RETURN;
        END

        DECLARE @sPreviousStatus NVARCHAR(100);
        SELECT TOP 1
            @sPreviousStatus = ISNULL(d.[sDigitizationStatus], N'Pending Department Check')
        FROM [dms].[Documents] d
        LEFT JOIN [master].[Status] st ON d.[iStatusId] = st.[iStatusId]
        WHERE d.[iDocId] = @iDocId
          AND (d.[bIsDeleted] = 0 OR d.[bIsDeleted] IS NULL)
          AND d.[bIsActive] = 1
          AND (
              (
                  (d.[sDigitizationStatus] = N'Pending Department Check' OR d.[iStatusId] = 22 OR st.[sStatusCode] = N'PENDING_DEPT_CHECK')
                  AND EXISTS (
                      SELECT 1 FROM [master].[CheckerBlockAssignment] cba
                      WHERE cba.[iCheckerUserId] = @iCheckerUserId
                        AND cba.[iWardId] = d.[iWardId]
                        AND cba.[bIsActive] = 1
                  )
              )
              OR
              (
                  (d.[sDigitizationStatus] = N'Under Department Review' OR d.[iStatusId] = 23 OR st.[sStatusCode] = N'UNDER_DEPT_REVIEW')
                  AND (
                      EXISTS (
                          SELECT 1 FROM [master].[CheckerBlockAssignment] cba
                          WHERE cba.[iCheckerUserId] = @iCheckerUserId
                            AND cba.[iWardId] = d.[iWardId]
                            AND cba.[bIsActive] = 1
                      )
                      OR d.[iAssignedCheckerId] = @iCheckerUserId
                  )
              )
          );

        IF @sPreviousStatus IS NULL
        BEGIN
            RAISERROR('Document not found, not in your assigned Block(s), or not in reviewable state.', 16, 1);
            RETURN;
        END

        DECLARE @sNewStatus   NVARCHAR(100);
        DECLARE @iNewStatusId INT;

        IF @sAction = 'Approve'
        BEGIN
            SET @sNewStatus = N'Approved';
            SELECT TOP 1 @iNewStatusId = iStatusId FROM [master].[Status]
            WHERE sStatus = N'Approved' OR sStatusCode = N'APPROVED';
        END
        ELSE IF @sAction = 'Reject'
        BEGIN
            SET @sNewStatus = N'Rejected';
            SELECT TOP 1 @iNewStatusId = iStatusId FROM [master].[Status]
            WHERE sStatus IN (N'Rejected', N'Department Rejected') OR sStatusCode IN (N'REJECTED', N'DEPT_REJECTED');
        END
        ELSE
        BEGIN
            SET @sNewStatus = N'Pending Agency Check';
            SELECT TOP 1 @iNewStatusId = iStatusId FROM [master].[Status]
            WHERE sStatus = N'Pending Agency Check' OR sStatusCode = N'PENDING_AGENCY_CHECK';
        END

        UPDATE [dms].[Documents]
        SET [sDigitizationStatus] = @sNewStatus,
            [iStatusId]           = ISNULL(@iNewStatusId, [iStatusId]),
            [iAssignedCheckerId]  = CASE WHEN @sAction = 'SendBack' THEN NULL ELSE @iCheckerUserId END,
            [dtClaimedAt]         = CASE WHEN @sAction = 'SendBack' THEN NULL ELSE COALESCE([dtClaimedAt], SYSDATETIMEOFFSET()) END,
            [dtUpdatedAt]         = SYSDATETIMEOFFSET()
        WHERE [iDocId] = @iDocId;

        DECLARE @RowsAffected INT = @@ROWCOUNT;

        IF @RowsAffected > 0
        BEGIN
            IF OBJECT_ID(N'[dms].[DigitizationStatusHistory]', N'U') IS NOT NULL
            BEGIN
                INSERT INTO [dms].[DigitizationStatusHistory] (
                    iDocId, iBatchId, sPreviousStatus, sNewStatus,
                    iActedByUserId, sRoleName, sRemarks, dtCreatedAt
                )
                SELECT
                    @iDocId,
                    d.[iBatchId],
                    @sPreviousStatus,
                    @sNewStatus,
                    @iCheckerUserId,
                    N'Department Checker',
                    ISNULL(@sRemarks, N'Level-2 QC: ' + @sAction + N' by Department Checker'),
                    SYSDATETIMEOFFSET()
                FROM [dms].[Documents] d
                WHERE d.[iDocId] = @iDocId;
            END
        END

        COMMIT TRANSACTION;
        SELECT @RowsAffected AS RowsAffected;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;

        DECLARE @ErrorMessage NVARCHAR(4000) = ERROR_MESSAGE();
        RAISERROR(@ErrorMessage, 16, 1);
    END CATCH
END;
GO
