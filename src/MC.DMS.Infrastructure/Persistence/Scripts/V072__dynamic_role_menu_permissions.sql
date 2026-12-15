-- ============================================================================
-- V072: Database-Driven Sidebar/Navbar Menu Items & Role Permissions Matrix
-- ============================================================================
-- Enables managing what each Role sees in the Sidebar, Top Navbar, and Routes
-- directly from SQL Server tables (and optional Admin UI) with ZERO rebuilds
-- or redeployments.
-- ============================================================================

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ----------------------------------------------------------------------------
-- 1. [master].[MenuItem] — Master Menu / Route Catalog
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[master].[MenuItem]', N'U') IS NULL
BEGIN
    CREATE TABLE [master].[MenuItem]
    (
        [iMenuId]                INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_MenuItem] PRIMARY KEY,
        [sMenuKey]               NVARCHAR(60)  NOT NULL,
        [sLabel]                 NVARCHAR(100) NOT NULL,
        [sTranslateKey]          NVARCHAR(100) NULL,
        [sIcon]                  NVARCHAR(100) NOT NULL CONSTRAINT [DF_MenuItem_sIcon] DEFAULT (N'fa-solid fa-circle'),
        [sRoute]                 NVARCHAR(200) NOT NULL,
        [sPlacement]             NVARCHAR(20)  NOT NULL CONSTRAINT [DF_MenuItem_sPlacement] DEFAULT (N'SIDEBAR'), -- 'SIDEBAR' | 'NAVBAR' | 'BOTH'
        [iParentMenuId]          INT NULL,
        [iDisplayOrder]          INT NOT NULL CONSTRAINT [DF_MenuItem_iDisplayOrder] DEFAULT ((100)),
        [bRequiresCreationRight] BIT NOT NULL CONSTRAINT [DF_MenuItem_bRequiresCreationRight] DEFAULT ((0)),
        [bIsActive]              BIT NOT NULL CONSTRAINT [DF_MenuItem_bIsActive] DEFAULT ((1)),
        [dtCreatedAt]            DATETIMEOFFSET(7) NOT NULL CONSTRAINT [DF_MenuItem_dtCreatedAt] DEFAULT (SYSDATETIMEOFFSET()),
        [dtUpdatedAt]            DATETIMEOFFSET(7) NOT NULL CONSTRAINT [DF_MenuItem_dtUpdatedAt] DEFAULT (SYSDATETIMEOFFSET())
    );
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UQ_MenuItem_sMenuKey'
      AND object_id = OBJECT_ID(N'[master].[MenuItem]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_MenuItem_sMenuKey]
    ON [master].[MenuItem] ([sMenuKey]);
END
GO

-- ----------------------------------------------------------------------------
-- 2. [master].[RoleMenuPermission] — Role x Menu Access Matrix
-- ----------------------------------------------------------------------------
IF OBJECT_ID(N'[master].[RoleMenuPermission]', N'U') IS NULL
BEGIN
    CREATE TABLE [master].[RoleMenuPermission]
    (
        [iRoleMenuId] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_RoleMenuPermission] PRIMARY KEY,
        [iRoleId]     INT NOT NULL,
        [iMenuId]     INT NOT NULL,
        [bCanView]    BIT NOT NULL CONSTRAINT [DF_RoleMenuPermission_bCanView] DEFAULT ((0)),
        [bCanCreate]  BIT NOT NULL CONSTRAINT [DF_RoleMenuPermission_bCanCreate] DEFAULT ((0)),
        [bCanEdit]    BIT NOT NULL CONSTRAINT [DF_RoleMenuPermission_bCanEdit] DEFAULT ((0)),
        [bCanDelete]  BIT NOT NULL CONSTRAINT [DF_RoleMenuPermission_bCanDelete] DEFAULT ((0)),
        [bCanApprove] BIT NOT NULL CONSTRAINT [DF_RoleMenuPermission_bCanApprove] DEFAULT ((0)),
        [bIsActive]   BIT NOT NULL CONSTRAINT [DF_RoleMenuPermission_bIsActive] DEFAULT ((1)),
        [iUpdatedBy]  INT NULL,
        [dtCreatedAt] DATETIMEOFFSET(7) NOT NULL CONSTRAINT [DF_RoleMenuPermission_dtCreatedAt] DEFAULT (SYSDATETIMEOFFSET()),
        [dtUpdatedAt] DATETIMEOFFSET(7) NOT NULL CONSTRAINT [DF_RoleMenuPermission_dtUpdatedAt] DEFAULT (SYSDATETIMEOFFSET()),
        CONSTRAINT [FK_RoleMenuPermission_Role] FOREIGN KEY ([iRoleId]) REFERENCES [master].[Role]([iRoleId]),
        CONSTRAINT [FK_RoleMenuPermission_Menu] FOREIGN KEY ([iMenuId]) REFERENCES [master].[MenuItem]([iMenuId])
    );
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UQ_RoleMenuPermission_Role_Menu'
      AND object_id = OBJECT_ID(N'[master].[RoleMenuPermission]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_RoleMenuPermission_Role_Menu]
    ON [master].[RoleMenuPermission] ([iRoleId], [iMenuId]);
END
GO

-- ----------------------------------------------------------------------------
-- 3. Seed All Standard Menu Items (Idempotent MERGE-style insert)
-- ----------------------------------------------------------------------------
DECLARE @SeedMenus TABLE
(
    [sMenuKey]               NVARCHAR(60)  NOT NULL PRIMARY KEY,
    [sLabel]                 NVARCHAR(100) NOT NULL,
    [sTranslateKey]          NVARCHAR(100) NULL,
    [sIcon]                  NVARCHAR(100) NOT NULL,
    [sRoute]                 NVARCHAR(200) NOT NULL,
    [sPlacement]             NVARCHAR(20)  NOT NULL,
    [iDisplayOrder]          INT           NOT NULL,
    [bRequiresCreationRight] BIT           NOT NULL
);

INSERT INTO @SeedMenus
    ([sMenuKey], [sLabel], [sTranslateKey], [sIcon], [sRoute], [sPlacement], [iDisplayOrder], [bRequiresCreationRight])
VALUES
    (N'dashboard',           N'Dashboard',                   N'sidebar.dashboard',          N'fa-solid fa-chart-pie',           N'/dashboard',                    N'SIDEBAR', 10,  0),
    (N'documents',           N'Document Status & Directory', N'sidebar.documents',          N'fa-solid fa-table-list',          N'/documents',                    N'SIDEBAR', 20,  0),
    (N'agency-checker',      N'Agency Checker Queue',        N'sidebar.agencyChecker',      N'fa-solid fa-clipboard-check',     N'/workflow/agency-checker',      N'SIDEBAR', 30,  0),
    (N'dept-admin',          N'Dept Allocation Queue',       N'sidebar.deptAdmin',          N'fa-solid fa-user-check',          N'/workflow/department-admin',    N'SIDEBAR', 40,  0),
    (N'dept-checker',        N'Dept Verification Queue',     N'sidebar.deptChecker',        N'fa-solid fa-clipboard-check',     N'/workflow/department-checker',  N'SIDEBAR', 50,  0),
    (N'supervisor-indexing', N'Document Receiving',          N'sidebar.supervisorIndexing', N'fa-solid fa-folder-plus',         N'/supervisor/indexing',          N'SIDEBAR', 60,  0),
    (N'guidelines',          N'Scan Guidelines',             N'sidebar.guidelines',         N'fa-solid fa-camera',              N'/documents/guidelines',         N'SIDEBAR', 70,  0),
    (N'upload',              N'Upload Document',             N'sidebar.upload',             N'fa-solid fa-cloud-arrow-up',      N'/documents/upload',             N'SIDEBAR', 80,  1),
    (N'metadata-entry',      N'Dynamic Metadata',            N'sidebar.metadataEntry',      N'fa-solid fa-file-pen',            N'/documents/metadata-entry',     N'SIDEBAR', 90,  1),
    (N'search',              N'Full-Text Search',            N'sidebar.search',             N'fa-solid fa-magnifying-glass',    N'/search',                       N'SIDEBAR', 100, 0),
    (N'categories',          N'Categories',                  N'sidebar.categories',         N'fa-solid fa-tags',                N'/admin/categories',             N'SIDEBAR', 110, 0),
    (N'deeds',               N'Deed Register',               N'sidebar.deeds',              N'fa-solid fa-scroll',              N'/deeds',                        N'SIDEBAR', 120, 0),
    (N'workflow',            N'Approval Workflow',           N'sidebar.workflow',           N'fa-solid fa-circle-check',        N'/workflow',                     N'SIDEBAR', 130, 0),
    (N'reports',             N'Reports',                     N'sidebar.reports',            N'fa-solid fa-chart-column',        N'/reports',                      N'SIDEBAR', 140, 0),
    (N'users',               N'User Management',             N'sidebar.users',              N'fa-solid fa-users',               N'/admin/users',                  N'SIDEBAR', 150, 0),
    (N'role-permissions',    N'Role & Menu Access',          NULL,                          N'fa-solid fa-key',                 N'/admin/role-permissions',       N'SIDEBAR', 155, 0),
    (N'ip-whitelist',        N'IP Whitelist',                N'sidebar.ipWhitelist',        N'fa-solid fa-shield-halved',       N'/admin/ip-whitelist',           N'SIDEBAR', 160, 0),
    (N'settings',            N'Settings / Blocks',           N'sidebar.settings',           N'fa-solid fa-gear',                N'/settings',                     N'SIDEBAR', 170, 0),
    (N'batch',               N'Batch Processing',            N'sidebar.batch',              N'fa-solid fa-bolt',                N'/batch',                        N'SIDEBAR', 180, 0),
    (N'merge',               N'Merge Files',                 N'sidebar.merge',              N'fa-solid fa-link',                N'/merge',                        N'SIDEBAR', 190, 0),
    (N'attendance',          N'Attendance',                  N'sidebar.attendance',         N'fa-solid fa-calendar-check',      N'/attendance',                   N'SIDEBAR', 200, 0),
    (N'whatsapp',            N'WhatsApp Hub',                N'sidebar.whatsapp',           N'fa-brands fa-whatsapp',           N'/whatsapp',                     N'SIDEBAR', 210, 0),
    (N'trash',               N'Trash',                       N'sidebar.trash',              N'fa-solid fa-trash-can',           N'/documents/trash',              N'SIDEBAR', 220, 0),
    (N'ai-processing',       N'AI Processing',               NULL,                          N'fa-solid fa-microchip',           N'/ai-processing',                N'SIDEBAR', 225, 0),
    (N'multilingual-demo',   N'🌐 Multilingual Demo',         NULL,                          N'fa-solid fa-language',            N'/multilingual-demo',            N'SIDEBAR', 230, 0);

INSERT INTO [master].[MenuItem]
    ([sMenuKey], [sLabel], [sTranslateKey], [sIcon], [sRoute], [sPlacement], [iDisplayOrder], [bRequiresCreationRight], [bIsActive])
SELECT
    sm.[sMenuKey], sm.[sLabel], sm.[sTranslateKey], sm.[sIcon], sm.[sRoute], sm.[sPlacement], sm.[iDisplayOrder], sm.[bRequiresCreationRight], 1
FROM @SeedMenus sm
WHERE NOT EXISTS (
    SELECT 1 FROM [master].[MenuItem] m WHERE m.[sMenuKey] = sm.[sMenuKey]
);

-- ----------------------------------------------------------------------------
-- 4. Seed Full Role x Menu Matrix (only inserts missing Role x Menu pairs so
--    manual admin edits are never overwritten on re-run)
-- ----------------------------------------------------------------------------
DECLARE @DefaultAllow TABLE
(
    [iRoleId]  INT          NOT NULL,
    [sMenuKey] NVARCHAR(60) NOT NULL,
    PRIMARY KEY ([iRoleId], [sMenuKey])
);

-- 1: Super Admin (All active items except ai-processing off unless enabled, or all)
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey])
SELECT 1, m.[sMenuKey]
FROM [master].[MenuItem] m
WHERE m.[sMenuKey] <> N'ai-processing';

-- 2: Department Admin (Zone Admin)
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey]) VALUES
    (2, N'dashboard'), (2, N'dept-admin'), (2, N'documents'), (2, N'reports'), (2, N'multilingual-demo');

-- 3: Department HoD
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey]) VALUES
    (3, N'dashboard'), (3, N'documents'), (3, N'guidelines'), (3, N'search'), (3, N'deeds'),
    (3, N'workflow'), (3, N'reports'), (3, N'attendance'), (3, N'multilingual-demo');

-- 4: Department Maker
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey]) VALUES
    (4, N'dashboard'), (4, N'documents'), (4, N'guidelines'), (4, N'upload'), (4, N'metadata-entry'),
    (4, N'search'), (4, N'batch'), (4, N'merge'), (4, N'reports'), (4, N'multilingual-demo');

-- 5: Department Checker
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey]) VALUES
    (5, N'dashboard'), (5, N'dept-checker'), (5, N'documents'), (5, N'guidelines'), (5, N'reports'), (5, N'multilingual-demo');

-- 6: Agency Admin
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey]) VALUES
    (6, N'dashboard'), (6, N'documents'), (6, N'guidelines'), (6, N'upload'), (6, N'metadata-entry'),
    (6, N'search'), (6, N'categories'), (6, N'users'), (6, N'batch'), (6, N'merge'), (6, N'multilingual-demo');

-- 7: Agency Maker
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey]) VALUES
    (7, N'dashboard'), (7, N'documents'), (7, N'guidelines'), (7, N'upload'), (7, N'metadata-entry'),
    (7, N'search'), (7, N'batch'), (7, N'merge'), (7, N'reports'), (7, N'multilingual-demo');

-- 8: Agency Checker
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey]) VALUES
    (8, N'dashboard'), (8, N'agency-checker'), (8, N'documents'), (8, N'guidelines'),
    (8, N'search'), (8, N'reports'), (8, N'multilingual-demo');

-- 9: Supervisor
INSERT INTO @DefaultAllow ([iRoleId], [sMenuKey]) VALUES
    (9, N'dashboard'), (9, N'supervisor-indexing'), (9, N'documents'), (9, N'guidelines'), (9, N'multilingual-demo');

-- Populate full Role x Menu matrix for any missing pairs
INSERT INTO [master].[RoleMenuPermission]
    ([iRoleId], [iMenuId], [bCanView], [bCanCreate], [bCanEdit], [bCanDelete], [bCanApprove], [bIsActive])
SELECT
    r.[iRoleId],
    m.[iMenuId],
    CASE WHEN da.[iRoleId] IS NOT NULL THEN 1 ELSE 0 END AS bCanView,
    CASE WHEN da.[iRoleId] IS NOT NULL AND (r.[iRoleId] IN (1, 4, 6, 7)) THEN 1 ELSE 0 END AS bCanCreate,
    CASE WHEN da.[iRoleId] IS NOT NULL AND (r.[iRoleId] IN (1, 2, 6)) THEN 1 ELSE 0 END AS bCanEdit,
    CASE WHEN da.[iRoleId] IS NOT NULL AND (r.[iRoleId] = 1) THEN 1 ELSE 0 END AS bCanDelete,
    CASE WHEN da.[iRoleId] IS NOT NULL AND (r.[iRoleId] IN (1, 2, 3, 5, 8)) THEN 1 ELSE 0 END AS bCanApprove,
    1
FROM [master].[Role] r
CROSS JOIN [master].[MenuItem] m
LEFT JOIN @DefaultAllow da
    ON da.[iRoleId] = r.[iRoleId]
   AND da.[sMenuKey] = m.[sMenuKey]
WHERE r.[bIsActive] = 1
  AND NOT EXISTS (
      SELECT 1
      FROM [master].[RoleMenuPermission] rmp
      WHERE rmp.[iRoleId] = r.[iRoleId]
        AND rmp.[iMenuId] = m.[iMenuId]
  );
GO

-- ----------------------------------------------------------------------------
-- 5. [master].[sp_GetMenusByRole] — Runtime Menu & Route Guard Feed
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [master].[sp_GetMenusByRole]
    @iRoleId INT,
    @iUserId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        m.[iMenuId]                AS menuId,
        m.[sMenuKey]               AS menuKey,
        m.[sLabel]                 AS label,
        m.[sTranslateKey]          AS translateKey,
        m.[sIcon]                  AS icon,
        m.[sRoute]                 AS [route],
        m.[sPlacement]             AS placement,
        m.[iParentMenuId]          AS parentMenuId,
        m.[iDisplayOrder]          AS displayOrder,
        m.[bRequiresCreationRight] AS requiresCreationRight,
        CAST(
            CASE
                WHEN @iRoleId = 1 AND m.[sMenuKey] IN (N'dashboard', N'users', N'role-permissions') THEN 1
                ELSE ISNULL(rmp.[bCanView], 0)
            END AS BIT
        ) AS canView,
        ISNULL(rmp.[bCanCreate],  CAST(CASE WHEN @iRoleId = 1 THEN 1 ELSE 0 END AS BIT)) AS canCreate,
        ISNULL(rmp.[bCanEdit],    CAST(CASE WHEN @iRoleId = 1 THEN 1 ELSE 0 END AS BIT)) AS canEdit,
        ISNULL(rmp.[bCanDelete],  CAST(CASE WHEN @iRoleId = 1 THEN 1 ELSE 0 END AS BIT)) AS canDelete,
        ISNULL(rmp.[bCanApprove], CAST(CASE WHEN @iRoleId = 1 THEN 1 ELSE 0 END AS BIT)) AS canApprove
    FROM [master].[MenuItem] m
    LEFT JOIN [master].[RoleMenuPermission] rmp
        ON m.[iMenuId] = rmp.[iMenuId]
       AND rmp.[iRoleId] = @iRoleId
       AND rmp.[bIsActive] = 1
    WHERE m.[bIsActive] = 1
      AND (
          (@iRoleId = 1 AND m.[sMenuKey] IN (N'dashboard', N'users', N'role-permissions'))
          OR rmp.[bCanView] = 1
      )
    ORDER BY m.[iDisplayOrder], m.[iMenuId];
END;
GO

-- ----------------------------------------------------------------------------
-- 6. [master].[sp_Admin_GetRoleMenuMatrix] — Super Admin Matrix View
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [master].[sp_Admin_GetRoleMenuMatrix]
    @iRoleId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        r.[iRoleId]                AS roleId,
        r.[sRoleName]              AS roleName,
        m.[iMenuId]                AS menuId,
        m.[sMenuKey]               AS menuKey,
        m.[sLabel]                 AS label,
        m.[sIcon]                  AS icon,
        m.[sRoute]                 AS [route],
        m.[sPlacement]             AS placement,
        m.[iDisplayOrder]          AS displayOrder,
        m.[bIsActive]              AS menuIsActive,
        ISNULL(rmp.[bCanView], 0)    AS canView,
        ISNULL(rmp.[bCanCreate], 0)  AS canCreate,
        ISNULL(rmp.[bCanEdit], 0)    AS canEdit,
        ISNULL(rmp.[bCanDelete], 0)  AS canDelete,
        ISNULL(rmp.[bCanApprove], 0) AS canApprove
    FROM [master].[Role] r
    CROSS JOIN [master].[MenuItem] m
    LEFT JOIN [master].[RoleMenuPermission] rmp
        ON r.[iRoleId] = rmp.[iRoleId]
       AND m.[iMenuId] = rmp.[iMenuId]
       AND rmp.[bIsActive] = 1
    WHERE r.[bIsActive] = 1
      AND (@iRoleId IS NULL OR r.[iRoleId] = @iRoleId)
    ORDER BY r.[iRoleId], m.[iDisplayOrder], m.[iMenuId];
END;
GO

-- ----------------------------------------------------------------------------
-- 7. [master].[sp_Admin_SaveRoleMenuPermissions] — Save Matrix Changes
-- ----------------------------------------------------------------------------
CREATE OR ALTER PROCEDURE [master].[sp_Admin_SaveRoleMenuPermissions]
    @iRoleId          INT,
    @sPermissionsJson NVARCHAR(MAX),
    @iUpdatedBy       INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (SELECT 1 FROM [master].[Role] WHERE [iRoleId] = @iRoleId AND [bIsActive] = 1)
    BEGIN
        THROW 50030, 'Target Role does not exist or is inactive.', 1;
    END

    DECLARE @Incoming TABLE
    (
        [iMenuId]       INT           NOT NULL PRIMARY KEY,
        [bCanView]      BIT           NOT NULL,
        [bCanCreate]    BIT           NOT NULL,
        [bCanEdit]      BIT           NOT NULL,
        [bCanDelete]    BIT           NOT NULL,
        [bCanApprove]   BIT           NOT NULL,
        [iDisplayOrder] INT           NULL,
        [sLabel]        NVARCHAR(100) NULL,
        [sPlacement]    NVARCHAR(20)  NULL
    );

    INSERT INTO @Incoming
        ([iMenuId], [bCanView], [bCanCreate], [bCanEdit], [bCanDelete], [bCanApprove], [iDisplayOrder], [sLabel], [sPlacement])
    SELECT
        j.[menuId],
        -- Fail-safe: Super Admin must always retain Dashboard, Users, and Role Permissions
        CASE WHEN @iRoleId = 1 AND m.[sMenuKey] IN (N'dashboard', N'users', N'role-permissions') THEN 1 ELSE ISNULL(j.[canView], 0) END,
        ISNULL(j.[canCreate], 0),
        ISNULL(j.[canEdit], 0),
        ISNULL(j.[canDelete], 0),
        ISNULL(j.[canApprove], 0),
        j.[displayOrder],
        NULLIF(LTRIM(RTRIM(j.[label])), N''),
        CASE WHEN j.[placement] IN (N'SIDEBAR', N'NAVBAR', N'BOTH') THEN j.[placement] ELSE NULL END
    FROM OPENJSON(@sPermissionsJson)
    WITH (
        [menuId]       INT           '$.menuId',
        [canView]      BIT           '$.canView',
        [canCreate]    BIT           '$.canCreate',
        [canEdit]      BIT           '$.canEdit',
        [canDelete]    BIT           '$.canDelete',
        [canApprove]   BIT           '$.canApprove',
        [displayOrder] INT           '$.displayOrder',
        [label]        NVARCHAR(100) '$.label',
        [placement]    NVARCHAR(20)  '$.placement'
    ) j
    INNER JOIN [master].[MenuItem] m ON j.[menuId] = m.[iMenuId];

    BEGIN TRANSACTION;

    -- Update existing RoleMenuPermission rows
    UPDATE rmp
    SET rmp.[bCanView]    = inc.[bCanView],
        rmp.[bCanCreate]  = inc.[bCanCreate],
        rmp.[bCanEdit]    = inc.[bCanEdit],
        rmp.[bCanDelete]  = inc.[bCanDelete],
        rmp.[bCanApprove] = inc.[bCanApprove],
        rmp.[bIsActive]   = 1,
        rmp.[iUpdatedBy]  = @iUpdatedBy,
        rmp.[dtUpdatedAt] = SYSDATETIMEOFFSET()
    FROM [master].[RoleMenuPermission] rmp
    INNER JOIN @Incoming inc ON rmp.[iMenuId] = inc.[iMenuId]
    WHERE rmp.[iRoleId] = @iRoleId;

    -- Insert any missing RoleMenuPermission rows
    INSERT INTO [master].[RoleMenuPermission]
        ([iRoleId], [iMenuId], [bCanView], [bCanCreate], [bCanEdit], [bCanDelete], [bCanApprove], [bIsActive], [iUpdatedBy], [dtCreatedAt], [dtUpdatedAt])
    SELECT
        @iRoleId,
        inc.[iMenuId],
        inc.[bCanView],
        inc.[bCanCreate],
        inc.[bCanEdit],
        inc.[bCanDelete],
        inc.[bCanApprove],
        1,
        @iUpdatedBy,
        SYSDATETIMEOFFSET(),
        SYSDATETIMEOFFSET()
    FROM @Incoming inc
    WHERE NOT EXISTS (
        SELECT 1
        FROM [master].[RoleMenuPermission] rmp
        WHERE rmp.[iRoleId] = @iRoleId
          AND rmp.[iMenuId] = inc.[iMenuId]
    );

    -- Optional global menu order / label / placement update from Admin UI
    UPDATE m
    SET m.[iDisplayOrder] = COALESCE(inc.[iDisplayOrder], m.[iDisplayOrder]),
        m.[sLabel]        = COALESCE(inc.[sLabel], m.[sLabel]),
        m.[sPlacement]    = COALESCE(inc.[sPlacement], m.[sPlacement]),
        m.[dtUpdatedAt]   = SYSDATETIMEOFFSET()
    FROM [master].[MenuItem] m
    INNER JOIN @Incoming inc ON m.[iMenuId] = inc.[iMenuId]
    WHERE (inc.[iDisplayOrder] IS NOT NULL AND inc.[iDisplayOrder] <> m.[iDisplayOrder])
       OR (inc.[sLabel] IS NOT NULL AND inc.[sLabel] <> m.[sLabel])
       OR (inc.[sPlacement] IS NOT NULL AND inc.[sPlacement] <> m.[sPlacement]);

    COMMIT TRANSACTION;

    SELECT COUNT(*) AS SavedCount FROM @Incoming;
END;
GO
