-- ============================================================================
-- Migration: V052__fix_user_lock_unlock_and_password_procedures.sql
-- Description: Standardize [sp_user_unlock_account], [sp_user_lock_account],
--              and [sp_user_update_password] to accept both @id and @iId parameters
--              and reliably update [master].[User].
-- ============================================================================

USE [mc_ludhiyana_db];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. Unlock Account Procedure
CREATE OR ALTER PROCEDURE [dbo].[sp_user_unlock_account]
    @id INT = NULL,
    @iId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @targetId INT = COALESCE(@id, @iId);

    UPDATE [master].[User]
    SET bIsLocked = 0,
        dtLockedUntil = NULL,
        iFailedLoginAttempts = 0,
        dtUpdated = GETUTCDATE()
    WHERE iUserId = @targetId;
END;
GO

-- 2. Lock Account Procedure
CREATE OR ALTER PROCEDURE [dbo].[sp_user_lock_account]
    @id INT = NULL,
    @iId INT = NULL,
    @lockedUntil DATETIME2 = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @targetId INT = COALESCE(@id, @iId);

    UPDATE [master].[User]
    SET bIsLocked = 1,
        dtLockedUntil = @lockedUntil,
        dtUpdated = GETUTCDATE()
    WHERE iUserId = @targetId;
END;
GO

-- 3. Update Failed Login Attempts Procedure
CREATE OR ALTER PROCEDURE [dbo].[sp_user_update_failed_login_attempts]
    @id INT = NULL,
    @iId INT = NULL,
    @attempts INT = 0
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @targetId INT = COALESCE(@id, @iId);

    UPDATE [master].[User]
    SET iFailedLoginAttempts = @attempts,
        dtUpdated = GETUTCDATE()
    WHERE iUserId = @targetId;
END;
GO

-- 4. Update Password Procedure
CREATE OR ALTER PROCEDURE [dbo].[sp_user_update_password]
    @id INT = NULL,
    @iId INT = NULL,
    @passwordHash NVARCHAR(500),
    @passwordSalt NVARCHAR(500),
    @passwordExpiresAt DATETIME2 = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @targetId INT = COALESCE(@id, @iId);

    UPDATE [master].[User]
    SET sPasswordHash = @passwordHash,
        sPasswordSalt = @passwordSalt,
        dtPasswordExpiresAt = @passwordExpiresAt,
        dtUpdated = GETUTCDATE()
    WHERE iUserId = @targetId;
END;
GO
