-- =====================================================================================
-- Migration: V057__create_controlled_sharing_and_whatsapp_tables.sql
-- Description: Creates missing [dms].[DocumentShareLinks] table and required lifecycle
--              stored procedures (sp_sharelink_insert, sp_sharelink_get_by_token,
--              sp_sharelink_deactivate, sp_sharelink_increment_views).
-- Note: WhatsApp and notification audit logs use the existing [Adt].[NotificationLogs]
--       table and [Adt].[sp_NotificationLog] procedure from V049.
-- =====================================================================================

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Table: [dms].[DocumentShareLinks] (Needed by ShareLinkRepository)
IF NOT EXISTS (SELECT * FROM sys.tables WHERE object_id = OBJECT_ID(N'[dms].[DocumentShareLinks]'))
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

        -- Controlled Sharing & Authentication Controls
        sTargetAudienceType NVARCHAR(30) NOT NULL DEFAULT 'ANYONE_WITH_PASSCODE', -- 'ANYONE_WITH_PASSCODE', 'SPECIFIC_USERS', 'SPECIFIC_ROLES', 'EXTERNAL_PARTY'
        jsAllowedUserIds NVARCHAR(MAX) NULL,                                      -- JSON array of user IDs: '[12, 14]'
        jsAllowedRoleIds NVARCHAR(MAX) NULL,                                      -- JSON array of role IDs: '[2, 5]'
        sRecipientPhone NVARCHAR(20) NULL,                                        -- External recipient phone for WhatsApp/OTP
        sRecipientEmail NVARCHAR(150) NULL,                                       -- External recipient email
        bRequireAuth BIT NOT NULL DEFAULT 1,                                      -- Recipient must authenticate
        bRequireOtp BIT NOT NULL DEFAULT 0,                                       -- 2FA OTP verification required
        bAllowDownload BIT NOT NULL DEFAULT 0,                                    -- Strict View-Only: 0 = download disabled
        bAllowPrint BIT NOT NULL DEFAULT 0,                                       -- Print disabled
        sOtpCodeHash NVARCHAR(256) NULL,                                          -- Hashed OTP for external recipients
        dtOtpExpiresAt DATETIME2 NULL,                                            -- OTP expiration
        
        CONSTRAINT FK_DocumentShareLinks_Documents FOREIGN KEY (udocument_id) 
            REFERENCES [dms].[Documents](iDocId)
    );

    CREATE NONCLUSTERED INDEX IX_DocumentShareLinks_Token 
        ON [dms].[DocumentShareLinks](saccess_token) 
        INCLUDE (udocument_id, ushared_by, dtexpires_at, bis_active, bAllowDownload);

    CREATE NONCLUSTERED INDEX IX_DocumentShareLinks_DocumentId 
        ON [dms].[DocumentShareLinks](udocument_id, dtcreated_at DESC);
END;
GO

-- 2. Procedure: [dbo].[sp_sharelink_insert]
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

-- 3. Procedure: [dbo].[sp_sharelink_get_by_token]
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

-- 4. Procedure: [dbo].[sp_sharelink_deactivate]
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

-- 5. Procedure: [dbo].[sp_sharelink_increment_views]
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
