-- =====================================================================================
-- Migration: V065__add_missing_audit_trail_and_share_links.sql
-- Description:
--   Safely creates missing Audit Trail and Share Links tables/procedures on mc_ludhiyana_db
--   WITHOUT dropping or touching any existing tables/procedures.
-- =====================================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- =====================================================================================
-- 1. Table: [Adt].[DocumentAuditTrail]
-- =====================================================================================
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id = s.schema_id WHERE s.name = 'Adt' AND t.name = 'DocumentAuditTrail')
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

    PRINT 'Created table [Adt].[DocumentAuditTrail] successfully.';
END
GO

-- =====================================================================================
-- 2. Procedure: [Adt].[sp_DocumentAuditTrail_Insert]
-- =====================================================================================
CREATE OR ALTER PROCEDURE [Adt].[sp_DocumentAuditTrail_Insert]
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

-- =====================================================================================
-- 3. Procedure: [Adt].[sp_DocumentAuditTrail_GetByDocument]
-- =====================================================================================
CREATE OR ALTER PROCEDURE [Adt].[sp_DocumentAuditTrail_GetByDocument]
(
    @iDocumentId INT,
    @page INT = 1,
    @pageSize INT = 50
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @offset INT = (@page - 1) * @pageSize;

    SELECT COUNT(1) AS TotalCount
    FROM [Adt].[DocumentAuditTrail]
    WHERE iDocumentId = @iDocumentId;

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

-- =====================================================================================
-- 4. Procedure: [Adt].[sp_DocumentAuditTrail_GetPaged]
-- =====================================================================================
CREATE OR ALTER PROCEDURE [Adt].[sp_DocumentAuditTrail_GetPaged]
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

    IF @toDate IS NOT NULL AND CONVERT(TIME, @toDate) = '00:00:00'
    BEGIN
        SET @toDate = DATEADD(MILLISECOND, -3, DATEADD(DAY, 1, CAST(CONVERT(DATE, @toDate) AS DATETIME2)));
    END;

    DECLARE @offset INT = (@page - 1) * @pageSize;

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

-- =====================================================================================
-- 5. Table: [dms].[DocumentShareLinks]
-- =====================================================================================
IF NOT EXISTS (SELECT 1 FROM sys.tables t JOIN sys.schemas s ON t.schema_id = s.schema_id WHERE s.name = 'dms' AND t.name = 'DocumentShareLinks')
BEGIN
    CREATE TABLE [dms].[DocumentShareLinks]
    (
        uid INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        udocument_id INT NOT NULL,
        ushared_by INT NOT NULL,
        saccess_token NVARCHAR(100) NOT NULL UNIQUE,
        spasscode_hash NVARCHAR(500) NULL,
        bis_redacted BIT NOT NULL DEFAULT 0,
        sredacted_storage_key NVARCHAR(500) NULL,
        dtexpires_at DATETIME2 NOT NULL,
        imax_views INT NULL,
        icurrent_views INT NOT NULL DEFAULT 0,
        bis_active BIT NOT NULL DEFAULT 1,
        dtcreated_at DATETIME2 NOT NULL DEFAULT SYSDATETIME(),

        sTargetAudienceType NVARCHAR(30) NOT NULL DEFAULT 'ANYONE_WITH_PASSCODE',
        jsAllowedUserIds NVARCHAR(MAX) NULL,
        jsAllowedRoleIds NVARCHAR(MAX) NULL,
        sRecipientPhone NVARCHAR(20) NULL,
        sRecipientEmail NVARCHAR(150) NULL,
        bRequireAuth BIT NOT NULL DEFAULT 1,
        bRequireOtp BIT NOT NULL DEFAULT 0,
        bAllowDownload BIT NOT NULL DEFAULT 0,
        bAllowPrint BIT NOT NULL DEFAULT 0,
        sOtpCodeHash NVARCHAR(256) NULL,
        dtOtpExpiresAt DATETIME2 NULL,
        
        CONSTRAINT FK_DocumentShareLinks_Documents FOREIGN KEY (udocument_id) 
            REFERENCES [dms].[Documents](iDocId)
    );

    CREATE NONCLUSTERED INDEX IX_DocumentShareLinks_Token 
        ON [dms].[DocumentShareLinks](saccess_token) 
        INCLUDE (udocument_id, ushared_by, dtexpires_at, bis_active, bAllowDownload);

    CREATE NONCLUSTERED INDEX IX_DocumentShareLinks_DocumentId 
        ON [dms].[DocumentShareLinks](udocument_id, dtcreated_at DESC);

    PRINT 'Created table [dms].[DocumentShareLinks] successfully.';
END;
GO

-- =====================================================================================
-- 6. Procedure: [dbo].[sp_sharelink_insert]
-- =====================================================================================
CREATE OR ALTER PROCEDURE [dbo].[sp_sharelink_insert]
(
    @id INT = 0,
    @documentId INT,
    @sharedBy INT,
    @accessToken NVARCHAR(500),
    @passcodeHash NVARCHAR(500) = NULL,
    @isRedacted BIT = 0,
    @redactedStorageKey NVARCHAR(500) = NULL,
    @expiresAt DATETIME2,
    @maxViews INT = NULL,
    @currentViews INT = 0,
    @isActive BIT = 1,
    @createdAt DATETIME2 = NULL,
    @targetAudienceType NVARCHAR(30) = 'ANYONE_WITH_PASSCODE',
    @allowedUserIds NVARCHAR(MAX) = NULL,
    @allowedRoleIds NVARCHAR(MAX) = NULL,
    @recipientPhone NVARCHAR(20) = NULL,
    @recipientEmail NVARCHAR(150) = NULL,
    @requireAuth BIT = 1,
    @requireOtp BIT = 0,
    @allowDownload BIT = 0,
    @allowPrint BIT = 0
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @createdAt IS NULL
        SET @createdAt = SYSDATETIME();

    INSERT INTO [dms].[DocumentShareLinks]
    (
        udocument_id,
        ushared_by,
        saccess_token,
        spasscode_hash,
        bis_redacted,
        sredacted_storage_key,
        dtexpires_at,
        imax_views,
        icurrent_views,
        bis_active,
        dtcreated_at,
        sTargetAudienceType,
        jsAllowedUserIds,
        jsAllowedRoleIds,
        sRecipientPhone,
        sRecipientEmail,
        bRequireAuth,
        bRequireOtp,
        bAllowDownload,
        bAllowPrint
    )
    VALUES
    (
        @documentId,
        @sharedBy,
        @accessToken,
        @passcodeHash,
        @isRedacted,
        @redactedStorageKey,
        @expiresAt,
        @maxViews,
        @currentViews,
        @isActive,
        @createdAt,
        @targetAudienceType,
        @allowedUserIds,
        @allowedRoleIds,
        @recipientPhone,
        @recipientEmail,
        @requireAuth,
        @requireOtp,
        @allowDownload,
        @allowPrint
    );

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END;
GO

-- =====================================================================================
-- 7. Procedure: [dbo].[sp_sharelink_get_by_token]
-- =====================================================================================
CREATE OR ALTER PROCEDURE [dbo].[sp_sharelink_get_by_token]
(
    @accessToken NVARCHAR(500)
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        uid,
        udocument_id,
        ushared_by,
        saccess_token,
        spasscode_hash,
        bis_redacted,
        sredacted_storage_key,
        dtexpires_at,
        imax_views,
        icurrent_views,
        bis_active,
        dtcreated_at,
        sTargetAudienceType,
        jsAllowedUserIds,
        jsAllowedRoleIds,
        sRecipientPhone,
        sRecipientEmail,
        bRequireAuth,
        bRequireOtp,
        bAllowDownload,
        bAllowPrint,
        sOtpCodeHash,
        dtOtpExpiresAt
    FROM [dms].[DocumentShareLinks]
    WHERE saccess_token = @accessToken;
END;
GO

-- =====================================================================================
-- 8. Procedure: [dbo].[sp_sharelink_deactivate]
-- =====================================================================================
CREATE OR ALTER PROCEDURE [dbo].[sp_sharelink_deactivate]
(
    @id INT
)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[DocumentShareLinks]
    SET bis_active = 0
    WHERE uid = @id;
END;
GO

-- =====================================================================================
-- 9. Procedure: [dbo].[sp_sharelink_increment_views]
-- =====================================================================================
CREATE OR ALTER PROCEDURE [dbo].[sp_sharelink_increment_views]
(
    @id INT
)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[DocumentShareLinks]
    SET icurrent_views = icurrent_views + 1
    WHERE uid = @id;
END;
GO
