-- ============================================================================
-- Migration: V056__create_document_audit_trail_and_fix_audit_log.sql
-- Description:
--   1. Fix [Adt].[sp_AuditLogInsert] to include @iUserId.
--   2. Create table [Adt].[DocumentAuditTrail] for granular document action logging.
--   3. Create stored procedures for inserting and querying document audit trail.
-- ============================================================================

-- 1. Fix [Adt].[sp_AuditLogInsert]
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Adt].[sp_AuditLogInsert]') AND type IN (N'P', N'PC'))
BEGIN
    EXEC('
    ALTER PROCEDURE [Adt].[sp_AuditLogInsert]
    (
        @sAction NVARCHAR(50),
        @sEntityType NVARCHAR(50),
        @iEntityId INT = NULL,
        @jsDetails NVARCHAR(MAX),
        @sIpAddress NVARCHAR(45) = NULL,
        @sUserAgent NVARCHAR(500) = NULL,
        @iUserId INT = NULL
    )
    AS
    BEGIN
        SET NOCOUNT ON;

        INSERT INTO [Adt].[AuditLogs]
        (
            iUserId,
            sAction,
            sEntityType,
            iEntityId,
            jsDetails,
            sIpAddress,
            sUserAgent,
            dtCreatedDate
        )
        OUTPUT INSERTED.iAuditId
        VALUES
        (
            @iUserId,
            @sAction,
            @sEntityType,
            @iEntityId,
            @jsDetails,
            @sIpAddress,
            @sUserAgent,
            SYSDATETIME()
        );
    END;
    ');
END
GO

-- 2. Create [Adt].[DocumentAuditTrail] Table
IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Adt].[DocumentAuditTrail]') AND type = N'U')
BEGIN
    CREATE TABLE [Adt].[DocumentAuditTrail]
    (
        iAuditTrailId       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY CLUSTERED,
        iDocumentId         INT NOT NULL,
        sDocumentNumber     NVARCHAR(100) NULL,
        iUserId             INT NULL,
        sUserName           NVARCHAR(150) NULL,
        sUserRole           NVARCHAR(50) NULL,
        sZoneName           NVARCHAR(50) NULL,
        sDepartmentName     NVARCHAR(100) NULL,
        sActionType         NVARCHAR(50) NOT NULL,
        sActionDescription  NVARCHAR(500) NOT NULL,
        jsOldValues         NVARCHAR(MAX) NULL,
        jsNewValues         NVARCHAR(MAX) NULL,
        sIpAddress          NVARCHAR(50) NOT NULL,
        sUserAgent          NVARCHAR(500) NULL,
        sLocationOrBranch   NVARCHAR(100) NULL,
        sAccessChannel      NVARCHAR(50) NOT NULL CONSTRAINT DF_DocumentAuditTrail_AccessChannel DEFAULT 'WebPortal',
        dtCreatedAt         DATETIME2 NOT NULL CONSTRAINT DF_DocumentAuditTrail_CreatedAt DEFAULT SYSDATETIME()
    );

    CREATE NONCLUSTERED INDEX [IX_DocumentAuditTrail_DocumentId] 
        ON [Adt].[DocumentAuditTrail](iDocumentId, dtCreatedAt DESC);

    CREATE NONCLUSTERED INDEX [IX_DocumentAuditTrail_UserId] 
        ON [Adt].[DocumentAuditTrail](iUserId, dtCreatedAt DESC);

    CREATE NONCLUSTERED INDEX [IX_DocumentAuditTrail_Action_Date] 
        ON [Adt].[DocumentAuditTrail](sActionType, dtCreatedAt DESC);
END
GO

-- 3. Procedure: [Adt].[sp_DocumentAuditTrail_Insert]
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Adt].[sp_DocumentAuditTrail_Insert]') AND type IN (N'P', N'PC'))
    DROP PROCEDURE [Adt].[sp_DocumentAuditTrail_Insert];
GO

CREATE PROCEDURE [Adt].[sp_DocumentAuditTrail_Insert]
(
    @iDocumentId         INT,
    @sDocumentNumber     NVARCHAR(100) = NULL,
    @iUserId             INT = NULL,
    @sUserName           NVARCHAR(150) = NULL,
    @sUserRole           NVARCHAR(50) = NULL,
    @sZoneName           NVARCHAR(50) = NULL,
    @sDepartmentName     NVARCHAR(100) = NULL,
    @sActionType         NVARCHAR(50),
    @sActionDescription  NVARCHAR(500),
    @jsOldValues         NVARCHAR(MAX) = NULL,
    @jsNewValues         NVARCHAR(MAX) = NULL,
    @sIpAddress          NVARCHAR(50),
    @sUserAgent          NVARCHAR(500) = NULL,
    @sLocationOrBranch   NVARCHAR(100) = NULL,
    @sAccessChannel      NVARCHAR(50) = 'WebPortal'
)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO [Adt].[DocumentAuditTrail]
    (
        iDocumentId,
        sDocumentNumber,
        iUserId,
        sUserName,
        sUserRole,
        sZoneName,
        sDepartmentName,
        sActionType,
        sActionDescription,
        jsOldValues,
        jsNewValues,
        sIpAddress,
        sUserAgent,
        sLocationOrBranch,
        sAccessChannel,
        dtCreatedAt
    )
    OUTPUT INSERTED.iAuditTrailId
    VALUES
    (
        @iDocumentId,
        @sDocumentNumber,
        @iUserId,
        @sUserName,
        @sUserRole,
        @sZoneName,
        @sDepartmentName,
        @sActionType,
        @sActionDescription,
        @jsOldValues,
        @jsNewValues,
        @sIpAddress,
        @sUserAgent,
        @sLocationOrBranch,
        @sAccessChannel,
        SYSDATETIME()
    );
END;
GO

-- 4. Procedure: [Adt].[sp_DocumentAuditTrail_GetByDocument]
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Adt].[sp_DocumentAuditTrail_GetByDocument]') AND type IN (N'P', N'PC'))
    DROP PROCEDURE [Adt].[sp_DocumentAuditTrail_GetByDocument];
GO

CREATE PROCEDURE [Adt].[sp_DocumentAuditTrail_GetByDocument]
(
    @iDocumentId INT,
    @page INT = 1,
    @pageSize INT = 50
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @offset INT = (@page - 1) * @pageSize;

    -- Total Count
    SELECT COUNT(1) AS TotalCount
    FROM [Adt].[DocumentAuditTrail]
    WHERE iDocumentId = @iDocumentId;

    -- Chronological Items (Most recent first)
    SELECT 
        iAuditTrailId,
        iDocumentId,
        sDocumentNumber,
        iUserId,
        sUserName,
        sUserRole,
        sZoneName,
        sDepartmentName,
        sActionType,
        sActionDescription,
        jsOldValues,
        jsNewValues,
        sIpAddress,
        sUserAgent,
        sLocationOrBranch,
        sAccessChannel,
        dtCreatedAt
    FROM [Adt].[DocumentAuditTrail]
    WHERE iDocumentId = @iDocumentId
    ORDER BY dtCreatedAt DESC, iAuditTrailId DESC
    OFFSET @offset ROWS
    FETCH NEXT @pageSize ROWS ONLY;
END;
GO

-- 5. Procedure: [Adt].[sp_DocumentAuditTrail_GetPaged]
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[Adt].[sp_DocumentAuditTrail_GetPaged]') AND type IN (N'P', N'PC'))
    DROP PROCEDURE [Adt].[sp_DocumentAuditTrail_GetPaged];
GO

CREATE PROCEDURE [Adt].[sp_DocumentAuditTrail_GetPaged]
(
    @fromDate DATETIME2 = NULL,
    @toDate DATETIME2 = NULL,
    @iUserId INT = NULL,
    @sActionType NVARCHAR(50) = NULL,
    @sZoneName NVARCHAR(50) = NULL,
    @sDepartmentName NVARCHAR(100) = NULL,
    @sSearchTerm NVARCHAR(100) = NULL,
    @page INT = 1,
    @pageSize INT = 20
)
AS
BEGIN
    SET NOCOUNT ON;

    -- If @toDate is provided with 00:00:00 time, extend it to include the entire day
    IF @toDate IS NOT NULL AND CONVERT(TIME, @toDate) = '00:00:00'
    BEGIN
        SET @toDate = DATEADD(MILLISECOND, -3, DATEADD(DAY, 1, CAST(CONVERT(DATE, @toDate) AS DATETIME2)));
    END;

    DECLARE @offset INT = (@page - 1) * @pageSize;

    -- Total Count
    SELECT COUNT(1) AS TotalCount
    FROM [Adt].[DocumentAuditTrail]
    WHERE (@fromDate IS NULL OR dtCreatedAt >= @fromDate)
      AND (@toDate IS NULL OR dtCreatedAt <= @toDate)
      AND (@iUserId IS NULL OR iUserId = @iUserId)
      AND (@sActionType IS NULL OR sActionType = @sActionType)
      AND (@sZoneName IS NULL OR sZoneName = @sZoneName)
      AND (@sDepartmentName IS NULL OR sDepartmentName = @sDepartmentName)
      AND (@sSearchTerm IS NULL OR (
            sDocumentNumber LIKE '%' + @sSearchTerm + '%'
            OR sUserName LIKE '%' + @sSearchTerm + '%'
            OR sActionDescription LIKE '%' + @sSearchTerm + '%'
            OR sIpAddress LIKE '%' + @sSearchTerm + '%'
      ));

    -- Paged Records
    SELECT 
        iAuditTrailId,
        iDocumentId,
        sDocumentNumber,
        iUserId,
        sUserName,
        sUserRole,
        sZoneName,
        sDepartmentName,
        sActionType,
        sActionDescription,
        jsOldValues,
        jsNewValues,
        sIpAddress,
        sUserAgent,
        sLocationOrBranch,
        sAccessChannel,
        dtCreatedAt
    FROM [Adt].[DocumentAuditTrail]
    WHERE (@fromDate IS NULL OR dtCreatedAt >= @fromDate)
      AND (@toDate IS NULL OR dtCreatedAt <= @toDate)
      AND (@iUserId IS NULL OR iUserId = @iUserId)
      AND (@sActionType IS NULL OR sActionType = @sActionType)
      AND (@sZoneName IS NULL OR sZoneName = @sZoneName)
      AND (@sDepartmentName IS NULL OR sDepartmentName = @sDepartmentName)
      AND (@sSearchTerm IS NULL OR (
            sDocumentNumber LIKE '%' + @sSearchTerm + '%'
            OR sUserName LIKE '%' + @sSearchTerm + '%'
            OR sActionDescription LIKE '%' + @sSearchTerm + '%'
            OR sIpAddress LIKE '%' + @sSearchTerm + '%'
      ))
    ORDER BY dtCreatedAt DESC, iAuditTrailId DESC
    OFFSET @offset ROWS
    FETCH NEXT @pageSize ROWS ONLY;
END;
GO
