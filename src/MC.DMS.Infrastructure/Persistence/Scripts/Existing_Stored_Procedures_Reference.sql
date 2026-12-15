USE [mc_ludhiyana_db]
GO
/****** Object:  StoredProcedure [Adt].[sp_AuditLogInsert]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [Adt].[sp_AuditLogInsert]
(
    @sAction NVARCHAR(50),
    @sEntityType NVARCHAR(50),
    @iEntityId INT = NULL,
    @jsDetails NVARCHAR(MAX),
    @sIpAddress NVARCHAR(45) = NULL,
    @sUserAgent NVARCHAR(500) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO [Adt].[AuditLogs]
    (
  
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
        @sAction,
        @sEntityType,
        @iEntityId,
        @jsDetails,
        @sIpAddress,
        @sUserAgent,
        SYSDATETIME()
    );
END;
GO
/****** Object:  StoredProcedure [Adt].[SP_NotificationLog_Insert]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO


CREATE   PROCEDURE [Adt].[SP_NotificationLog_Insert]
(
    @iUserId INT,
    @sChannel NVARCHAR(20),
    @sTemplateName NVARCHAR(100) = NULL,
    @sMessageContent NVARCHAR(MAX),
    @sDeliveryStatus NVARCHAR(20),
    @sExternalMessageId NVARCHAR(200) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO [Adt].[NotificationLogs]
    (
        iUserId,
        sChannel,
        sTemplateName,
        sMessageContent,
        sDeliveryStatus,
        iRetryCount,
        sExternalMessageId,
        dtCreatedAt
    )
    OUTPUT INSERTED.iNotificationLogId
    VALUES
    (
        @iUserId,
        @sChannel,
        @sTemplateName,
        @sMessageContent,
        @sDeliveryStatus,
        0,
        @sExternalMessageId,
        SYSDATETIME()
    );
END;
GO
/****** Object:  StoredProcedure [Adt].[sp_notificationlog_update_status]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
create PROCEDURE [Adt].[sp_notificationlog_update_status]
    @iId int,
    @sDeliveryStatus NVARCHAR(50),
    @dtDeliveredAt DATETIME2 = NULL
AS
BEGIN
    UPDATE [Adt].[NotificationLogs]
    SET sDeliveryStatus = @sDeliveryStatus, dtDeliveredAt = @dtDeliveredAt
    WHERE iNotificationLogId = @iId;
END;

GO
/****** Object:  StoredProcedure [Adt].[SP_RecordLoginAttempt]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [Adt].[SP_RecordLoginAttempt]
(
      @iUserId INT,
      @sIpAddress NVARCHAR(45),
      @bIsSuccess BIT,
      @sFailureReason NVARCHAR(200) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Record Login Attempt
    INSERT INTO Adt.LoginHistory
    (
        iUserId,
        dtLoginAt,
        sIpAddress,
        bIsSuccess,
        sFailureReason,
        dtCreatedDate
    )
    VALUES
    (
        @iUserId,
        GETDATE(),
        @sIpAddress,
        @bIsSuccess,
        @sFailureReason,
        GETDATE()
    );

    -- Successful Login
    IF (@bIsSuccess = 1)
    BEGIN
        UPDATE master.[User]
        SET
            iFailedLoginAttempts = 0,
            dtLastLogin = GETDATE(),
            bIsLocked = 0,
            dtLockedUntil = NULL,
            dtUpdated = GETDATE()
        WHERE iUserId = @iUserId;
    END
    ELSE
    BEGIN
        -- Increase Failed Attempts
        UPDATE master.[User]
        SET
            iFailedLoginAttempts = iFailedLoginAttempts + 1,
            dtUpdated = GETDATE()
        WHERE iUserId = @iUserId;

        -- Lock Account After 5 Failed Attempts
        UPDATE master.[User]
        SET
            bIsLocked = 1,
            dtLockedUntil = DATEADD(MINUTE, 30, GETDATE()),
            dtUpdated = GETDATE()
        WHERE iUserId = @iUserId
          AND iFailedLoginAttempts >= 5;
    END
END;
GO
/****** Object:  StoredProcedure [Adt].[SP_UserLoginAttempt]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [Adt].[SP_UserLoginAttempt]
(
      @iUserId INT,
      @sIpAddress NVARCHAR(45),
      @bIsSuccess BIT,
      @sFailureReason NVARCHAR(200) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Record Login Attempt
    INSERT INTO Adt.LoginHistory
    (
        iUserId,
        dtLoginAt,
        sIpAddress,
        bIsSuccess,
        sFailureReason,
        dtCreatedDate
    )
    VALUES
    (
        @iUserId,
        GETDATE(),
        @sIpAddress,
        @bIsSuccess,
        @sFailureReason,
        GETDATE()
    );

    -- Successful Login
    IF (@bIsSuccess = 1)
    BEGIN
        UPDATE master.[User]
        SET
            iFailedLoginAttempts = 0,
            dtLastLogin = GETDATE(),
            bIsLocked = 0,
            dtLockedUntil = NULL,
            dtUpdated = GETDATE()
        WHERE iUserId = @iUserId;
    END
    ELSE
    BEGIN
        -- Increase Failed Attempts
        UPDATE master.[User]
        SET
            iFailedLoginAttempts = iFailedLoginAttempts + 1,
            dtUpdated = GETDATE()
        WHERE iUserId = @iUserId;

        -- Lock Account After 5 Failed Attempts
        UPDATE master.[User]
        SET
            bIsLocked = 1,
            dtLockedUntil = DATEADD(MINUTE, 30, GETDATE()),
            dtUpdated = GETDATE()
        WHERE iUserId = @iUserId
          AND iFailedLoginAttempts >= 5;
    END
END;
GO
/****** Object:  StoredProcedure [Audit].[sp_record_login_attempt]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [Audit].[sp_record_login_attempt]
(
      @uuser_id UNIQUEIDENTIFIER
    , @sip_address NVARCHAR(45)
    , @bis_successful BIT
    , @sfailure_reason NVARCHAR(500)=NULL
)
AS
BEGIN

SET NOCOUNT ON;

INSERT INTO audit.login_history
(
uuser_id,
dtlogin_at,
sip_address,
bis_successful,
sfailure_reason
)
VALUES
(
@uuser_id,
GETDATE(),
@sip_address,
@bis_successful,
@sfailure_reason
);

IF(@bis_successful=1)
BEGIN

UPDATE core.users
SET
ifailed_login_attempts=0,
dtlast_login_at=GETDATE(),
bis_locked=0,
dtlocked_until=NULL
WHERE uid=@uuser_id;

END
ELSE
BEGIN

UPDATE core.users
SET
ifailed_login_attempts=ifailed_login_attempts+1
WHERE uid=@uuser_id;

UPDATE core.users
SET
bis_locked=1,
dtlocked_until=DATEADD(MINUTE,30,GETDATE())
WHERE
uid=@uuser_id
AND ifailed_login_attempts>=5;

END

END

GO
/****** Object:  StoredProcedure [dbo].[sp_login_history_insert]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [dbo].[sp_login_history_insert]
    @userId INT,
    @ipAddress VARCHAR(50),
    @userAgent NVARCHAR(500),
    @status VARCHAR(20),
    @failureReason NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Assuming LoginHistory table exists with similar int mappings.
    -- If your LoginHistory table uses different columns, please adjust below.
    INSERT INTO Audit.LoginHistory (
        iUserId, sIpAddress, sUserAgent, sStatus, sFailureReason, dtLoginAt
    )
    VALUES (
        @userId, @ipAddress, @userAgent, @status, @failureReason, GETUTCDATE()
    );

    SELECT CAST(SCOPE_IDENTITY() AS INT);
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_login_history_update_logout]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [dbo].[sp_login_history_update_logout]
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE Audit.LoginHistory
    SET dtLogoutAt = GETUTCDATE()
    WHERE iId = @id;
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_loginhistory_count_by_user]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dbo].[sp_loginhistory_count_by_user]
    @userId UNIQUEIDENTIFIER,
    @fromDate DATETIME2 = NULL,
    @toDate DATETIME2 = NULL
AS
BEGIN
    SELECT COUNT(*) 
    FROM Audit.login_history
    WHERE uuser_id = @userId
      AND (@fromDate IS NULL OR dtlogin_at >= @fromDate)
      AND (@toDate IS NULL OR dtlogin_at <= @toDate);
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_loginhistory_get_by_user]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dbo].[sp_loginhistory_get_by_user]
    @userId UNIQUEIDENTIFIER,
    @fromDate DATETIME2 = NULL,
    @toDate DATETIME2 = NULL,
    @Offset INT,
    @Limit INT
AS
BEGIN
    SELECT uid, uuser_id, dtlogin_at, dtlogout_at, sip_address, bis_successful,
           sfailure_reason, isession_duration_minutes
    FROM Audit.login_history
    WHERE uuser_id = @userId
      AND (@fromDate IS NULL OR dtlogin_at >= @fromDate)
      AND (@toDate IS NULL OR dtlogin_at <= @toDate)
    ORDER BY dtlogin_at DESC
    OFFSET @Offset ROWS FETCH NEXT @Limit ROWS ONLY;
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_loginhistory_insert]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dbo].[sp_loginhistory_insert]
    @userId INT,
    @ipAddress NVARCHAR(45) = NULL,
    @isSuccessful BIT,
    @failureReason NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO [Adt].[LoginHistory]
    (
        iUserId,
        dtLoginAt,
        sIpAddress,
        bIsSuccess,
        sFailureReason,
        dtCreatedDate
    )
    OUTPUT INSERTED.iLoginHistoryId
    VALUES
    (
        @userId,
        SYSDATETIME(),
        @ipAddress,
        @isSuccessful,
        @failureReason,
        SYSDATETIME()
    );
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_loginhistory_record_logout]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dbo].[sp_loginhistory_record_logout]
    @id int
AS
BEGIN
    UPDATE [Adt].[LoginHistory]
    SET dtLogoutAt = GETDATE(),
        iSessionDurationMinutes = DATEDIFF(MINUTE, dtLoginAt, GETDATE())
    WHERE iUserId = @id AND dtLogoutAt IS NULL;
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_user_lock_account]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [dbo].[sp_user_lock_account]
    @id INT,
    @lockedUntil DATETIME2
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE master.[User]
    SET bIsLocked = 1, dtLockedUntil = @lockedUntil, dtUpdated = GETUTCDATE()
    WHERE iUserId = @id;
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_user_unlock_account]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [dbo].[sp_user_unlock_account]
    @id UNIQUEIDENTIFIER
AS
BEGIN
    UPDATE Core.users
    SET bis_locked = 0, dtlocked_until = NULL, ifailed_login_attempts = 0, dtupdated_at = GETDATE()
    WHERE uid = @id;
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_user_update]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dbo].[sp_user_update]
    @id UNIQUEIDENTIFIER,
    @email NVARCHAR(256),
    @phone NVARCHAR(20) = NULL,
    @whatsappNumber NVARCHAR(20) = NULL,
    @roleId UNIQUEIDENTIFIER,
    @departmentId UNIQUEIDENTIFIER,
    @zoneId UNIQUEIDENTIFIER,
    @fullName NVARCHAR(200),
    @avatarUrl NVARCHAR(500) = NULL,
    @languagePreference NVARCHAR(10)
AS
BEGIN
    UPDATE Core.users
    SET semail = @email,
        sphone = @phone,
        swhatsapp_number = @whatsappNumber,
        urole_id = @roleId,
        udepartment_id = @departmentId,
        uzone_id = @zoneId,
        sfull_name = @fullName,
        savatar_url = @avatarUrl,
        slanguage_preference = @languagePreference,
        dtupdated_at = GETDATE()
    WHERE uid = @id;
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_user_update_failed_login_attempts]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [dbo].[sp_user_update_failed_login_attempts]
    @id INT,
    @attempts INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE master.[User]
    SET iFailedLoginAttempts = @attempts, dtUpdated = GETUTCDATE()
    WHERE iUserId = @id;
END;
GO
/****** Object:  StoredProcedure [dbo].[sp_user_update_password]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dbo].[sp_user_update_password]
    @id INT,                        -- Changed from UNIQUEIDENTIFIER to INT
    @passwordHash NVARCHAR(500),
    @passwordSalt NVARCHAR(500),
    @passwordExpiresAt DATETIME2
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [master].[User]
    SET sPasswordHash = @passwordHash,
        sPasswordSalt = @passwordSalt,
        dtPasswordExpiresAt = @passwordExpiresAt
    WHERE iUserId = @id;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_AgencyChecker_ClaimDocument]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_AgencyChecker_ClaimDocument]
    @iDocId INT,
    @iCheckerUserId INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @UnderReviewStatusId INT;
    SELECT TOP 1 @UnderReviewStatusId = iStatusId 
    FROM [master].[Status] 
    WHERE sStatus = 'Under Agency Review' OR sStatusCode = 'UNDER_AGENCY_REVIEW';

    UPDATE [dms].[Documents]
    SET iAssignedCheckerId = @iCheckerUserId,
        sDigitizationStatus = 'Under Agency Review',
        iStatusId = ISNULL(@UnderReviewStatusId, iStatusId),
        dtClaimedAt = SYSDATETIMEOFFSET(),
        dtUpdatedAt = SYSDATETIMEOFFSET()
    WHERE iDocId = @iDocId
      AND iAssignedCheckerId IS NULL;

    DECLARE @RowsAffected INT = @@ROWCOUNT;

    IF @RowsAffected > 0
    BEGIN
        IF OBJECT_ID(N'[dms].[DigitizationStatusHistory]', N'U') IS NOT NULL
        BEGIN
            INSERT INTO [dms].[DigitizationStatusHistory] (
                iDocId, iBatchId, sPreviousStatus, sNewStatus, iActedByUserId, sRoleName, sRemarks, dtCreatedAt
            )
            SELECT 
                @iDocId, iBatchId, 'Pending Agency Check', 'Under Agency Review', @iCheckerUserId, 'Agency Checker', 'Claimed document into personal bucket for review', SYSDATETIMEOFFSET()
            FROM [dms].[Documents]
            WHERE iDocId = @iDocId;
        END
        ELSE IF OBJECT_ID(N'[dms].[digitization_status_history]', N'U') IS NOT NULL
        BEGIN
            INSERT INTO [dms].[digitization_status_history] (
                iDocId, iBatchId, sPreviousStatus, sNewStatus, iActedByUserId, sRoleName, sRemarks, dtCreatedAt
            )
            SELECT 
                @iDocId, iBatchId, 'Pending Agency Check', 'Under Agency Review', @iCheckerUserId, 'Agency Checker', 'Claimed document into personal bucket for review', SYSDATETIMEOFFSET()
            FROM [dms].[Documents]
            WHERE iDocId = @iDocId;
        END
    END

    SELECT @RowsAffected AS RowsAffected;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_AgencyChecker_GetDashboardCounts]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_AgencyChecker_GetDashboardCounts]
    @iCheckerUserId INT = NULL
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
        ) AS PendingCount,

        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s
                ON d.iStatusId = s.iStatusId
            WHERE (@iCheckerUserId IS NOT NULL AND d.iAssignedCheckerId = @iCheckerUserId)
              AND (d.sDigitizationStatus = 'Under Agency Review' OR d.iStatusId = 21 OR s.sStatusCode = 'UNDER_AGENCY_REVIEW')
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS MyBucketCount,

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
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            INNER JOIN [master].[Status] s
                ON d.iStatusId = s.iStatusId
            WHERE s.sStatus = 'Pending Agency Check'
              AND d.dtQcSlaDeadline IS NOT NULL
              AND SYSDATETIMEOFFSET() > d.dtQcSlaDeadline
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS SlaBreachedCount

    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_AgencyChecker_GetMyBucketPaged]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_AgencyChecker_GetMyBucketPaged]
    @iCheckerUserId INT,
    @iPage INT = 1,
    @iPageSize INT = 20,
    @sSearchText NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Offset INT = (@iPage - 1) * @iPageSize;

    SELECT 
        d.iDocId,
        d.sDocTitle,
        d.sFileName,
        d.dFileSize,
        d.sMimeType,
        d.sFilePath,
        d.iBatchId,
        b.sBatchNumber,
        d.iDepartmentId,
        dept.sDepartmentName,
        d.iExpectedPageCount,
        d.iScannedPageCount,
        d.iStatusId,
        ISNULL(st.sStatus, ISNULL(d.sDigitizationStatus, 'Under Agency Review')) AS sStatus,
        d.iAssignedCheckerId,
        d.dtClaimedAt,
        d.iUploadedBy AS iScannedByUserId,
        u.sFullName AS sScannedByUserName,
        d.dtCreatedDate AS dtScannedAt,
        d.dtQcSubmittedAt,
        d.dtQcSlaDeadline,

        CAST(
            DATEDIFF(
                MINUTE,
                ISNULL(d.dtClaimedAt, d.dtCreatedDate),
                SYSDATETIMEOFFSET()
            ) / 60.0 
            AS DECIMAL(10,2)
        ) AS dAgingHours,

        CASE 
            WHEN d.dtQcSlaDeadline IS NOT NULL
                 AND SYSDATETIMEOFFSET() > d.dtQcSlaDeadline 
            THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS bIsSlaBreached,

        COUNT(*) OVER() AS TotalCount

    FROM [dms].[Documents] d

    LEFT JOIN [dms].[DigitizationBatches] b
        ON d.iBatchId = b.iBatchId

    LEFT JOIN [master].[Department] dept
        ON d.iDepartmentId = dept.iDepartmentId

    LEFT JOIN [master].[User] u
        ON d.iUploadedBy = u.iUserId

    LEFT JOIN [master].[Status] st
        ON d.iStatusId = st.iStatusId

    WHERE d.iAssignedCheckerId = @iCheckerUserId
      AND (d.sDigitizationStatus = 'Under Agency Review' OR d.iStatusId = 21 OR st.sStatusCode = 'UNDER_AGENCY_REVIEW')
      AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
      AND d.bIsActive = 1
      AND (
            @sSearchText IS NULL
            OR d.sDocTitle LIKE '%' + @sSearchText + '%'
            OR d.sFileName LIKE '%' + @sSearchText + '%'
            OR b.sBatchNumber LIKE '%' + @sSearchText + '%'
          )

    ORDER BY d.dtClaimedAt DESC

    OFFSET @Offset ROWS
    FETCH NEXT @iPageSize ROWS ONLY

    FOR JSON PATH;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_AgencyChecker_GetPendingDocs]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dms].[sp_AgencyChecker_GetPendingDocs]
    @iPage INT = 1,
    @iPageSize INT = 20,
    @iDepartmentId INT = NULL,
    @sSearchText NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Offset INT = (@iPage - 1) * @iPageSize;

    SELECT 
        d.iDocId,
        d.sDocTitle,
        d.sFileName,
        d.dFileSize,
        d.sMimeType,
        d.sFilePath,
        d.iBatchId,
        b.sBatchNumber,
        d.iDepartmentId,
        dept.sDepartmentName,
        d.iExpectedPageCount,
        d.iScannedPageCount,
        d.iStatusId,
        st.sStatus,
        d.iUploadedBy AS iScannedByUserId,
        u.sFullName AS sScannedByUserName,
        d.dtCreatedDate AS dtScannedAt,
        d.dtQcSubmittedAt,
        d.dtQcSlaDeadline,

        CAST(
            DATEDIFF(
                MINUTE,
                ISNULL(d.dtQcSubmittedAt, d.dtCreatedDate),
                SYSDATETIMEOFFSET()
            ) / 60.0 
            AS DECIMAL(10,2)
        ) AS dAgingHours,

        CASE 
            WHEN d.dtQcSlaDeadline IS NOT NULL
                 AND SYSDATETIMEOFFSET() > d.dtQcSlaDeadline 
            THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS bIsSlaBreached,

        COUNT(*) OVER() AS TotalCount

    FROM [dms].[Documents] d

    LEFT JOIN [dms].[DigitizationBatches] b
        ON d.iBatchId = b.iBatchId

    LEFT JOIN [master].[Department] dept
        ON d.iDepartmentId = dept.iDepartmentId

    LEFT JOIN [master].[User] u
        ON d.iUploadedBy = u.iUserId

    INNER JOIN [master].[Status] st
        ON d.iStatusId = st.iStatusId

    WHERE (st.sStatus = 'Pending Agency Check' OR d.sDigitizationStatus = 'Pending Agency Check' OR d.iStatusId = 20)
      AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
      AND d.bIsActive = 1
      AND d.iAssignedCheckerId IS NULL
      AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId)
      AND (
            @sSearchText IS NULL
            OR d.sDocTitle LIKE '%' + @sSearchText + '%'
            OR d.sFileName LIKE '%' + @sSearchText + '%'
            OR b.sBatchNumber LIKE '%' + @sSearchText + '%'
          )

    ORDER BY d.dtCreatedDate ASC

    OFFSET @Offset ROWS
    FETCH NEXT @iPageSize ROWS ONLY

    FOR JSON PATH;
END
GO
/****** Object:  StoredProcedure [dms].[sp_AgencyChecker_ReviewDocument]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_AgencyChecker_ReviewDocument]
    @iDocId INT,
    @iCheckerUserId INT,
    @sDecision NVARCHAR(20),       -- 'approve', 'reject', 'remark'
    @bIsLegible BIT = 1,
    @bIsPageCountMatched BIT = 1,
    @bIsMarginAligned BIT = 1,
    @bIsComplete BIT = 1,
    @sRejectionCategory NVARCHAR(100) = NULL,
    @sRemarks NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;

    BEGIN TRY
        DECLARE @BatchId INT;
        DECLARE @AssignedChecker INT;

        SELECT 
            @BatchId = iBatchId,
            @AssignedChecker = iAssignedCheckerId
        FROM [dms].[Documents] 
        WHERE iDocId = @iDocId;

        IF @AssignedChecker IS NULL OR @AssignedChecker <> @iCheckerUserId
        BEGIN
            RAISERROR('Document is not assigned to the requesting Agency Checker.', 16, 1);
            ROLLBACK TRANSACTION;
            RETURN;
        END

        -- Clean empty string / whitespace parameters to NULL for constraint compliance
        IF @sDecision = 'approve' OR LTRIM(RTRIM(ISNULL(@sRejectionCategory, ''))) = ''
        BEGIN
            SET @sRejectionCategory = NULL;
        END

        IF LTRIM(RTRIM(ISNULL(@sRemarks, ''))) = ''
        BEGIN
            SET @sRemarks = NULL;
        END

        -- 1. Insert Review Audit Entry
        INSERT INTO [dms].[AgencyCheckerReviews] (
            iDocId, iBatchId, iCheckerUserId, sDecision, 
            bIsLegible, bIsPageCountMatched, bIsMarginAligned, bIsComplete, 
            sRejectionCategory, sRemarks, dtReviewedAt
        )
        VALUES (
            @iDocId, @BatchId, @iCheckerUserId, @sDecision,
            @bIsLegible, @bIsPageCountMatched, @bIsMarginAligned, @bIsComplete,
            @sRejectionCategory, @sRemarks, SYSDATETIMEOFFSET()
        );

        -- 2. Log Status History (Supports both PascalCase and snake_case table names)
        IF OBJECT_ID(N'[dms].[DigitizationStatusHistory]', N'U') IS NOT NULL
        BEGIN
            INSERT INTO [dms].[DigitizationStatusHistory] (
                iDocId, iBatchId, sPreviousStatus, sNewStatus, iActedByUserId, sRoleName, sRemarks, dtCreatedAt
            )
            VALUES (
                @iDocId, @BatchId, 'Under Agency Review', @sDecision, @iCheckerUserId, 'Agency Checker', @sRemarks, SYSDATETIMEOFFSET()
            );
        END
        ELSE IF OBJECT_ID(N'[dms].[digitization_status_history]', N'U') IS NOT NULL
        BEGIN
            INSERT INTO [dms].[digitization_status_history] (
                iDocId, iBatchId, sPreviousStatus, sNewStatus, iActedByUserId, sRoleName, sRemarks, dtCreatedAt
            )
            VALUES (
                @iDocId, @BatchId, 'Under Agency Review', @sDecision, @iCheckerUserId, 'Agency Checker', @sRemarks, SYSDATETIMEOFFSET()
            );
        END

        -- 3. Update Document Status to 'Pending Department Check' if approved, or 'Agency Rejected' if rejected
        DECLARE @NewStatusName NVARCHAR(50) = CASE WHEN @sDecision = 'approve' THEN 'Pending Department Check' ELSE 'Agency Rejected' END;
        DECLARE @NewStatusId INT;

        SELECT TOP 1 @NewStatusId = iStatusId 
        FROM [master].[Status] 
        WHERE sStatus = @NewStatusName OR sStatusCode = CASE WHEN @sDecision = 'approve' THEN 'PENDING_DEPT_CHECK' ELSE 'AGENCY_REJECTED' END;

        UPDATE [dms].[Documents]
        SET sDigitizationStatus = @NewStatusName,
            iStatusId = ISNULL(@NewStatusId, CASE WHEN @sDecision = 'approve' THEN 22 ELSE 24 END),
            dtUpdatedAt = SYSDATETIMEOFFSET()
        WHERE iDocId = @iDocId;

        -- 4. Update Batch Counters if applicable
        IF @BatchId IS NOT NULL AND @sDecision = 'approve'
        BEGIN
            UPDATE [dms].[DigitizationBatches]
            SET iAgencyApprovedCount = iAgencyApprovedCount + 1,
                dtUpdatedAt = SYSDATETIMEOFFSET()
            WHERE iBatchId = @BatchId;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;

        DECLARE @ErrorMessage NVARCHAR(4000) = ERROR_MESSAGE();
        RAISERROR(@ErrorMessage, 16, 1);
    END CATCH
END;
GO
/****** Object:  StoredProcedure [dms].[sp_airesult_merge_tag]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_airesult_merge_tag]
    @documentId INT,
    @tagName NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (
        SELECT 1 FROM [Document].[document_tags]
        WHERE udocument_id = @documentId AND stag_name = @tagName
    )
    BEGIN
        INSERT INTO [Document].[document_tags] (udocument_id, stag_name, dtcreated_at)
        VALUES (@documentId, @tagName, SYSDATETIME());
    END
END
GO
/****** Object:  StoredProcedure [dms].[sp_airesult_update_document_classification]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_airesult_update_document_classification]
    @documentId INT,
    @aiClassification NVARCHAR(200),
    @aiConfidence DECIMAL(5,2)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[Documents]
    SET sAIClassification = @aiClassification,
        dAIConfidence     = @aiConfidence,
        dtUpdatedAt       = SYSDATETIME()
    WHERE iDocId = @documentId;

    SELECT @@ROWCOUNT AS RowsAffected;
END
GO
/****** Object:  StoredProcedure [dms].[SP_DashboardCounts]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
--[dms].[SP_DashboardCounts] @UserId=null,@FromDate=null,@ToDate=null;

CREATE PROCEDURE [dms].[SP_DashboardCounts]
(
    @UserId   INT  = NULL,
    @FromDate DATE = NULL,
    @ToDate   DATE = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ToDateExclusive DATE = CASE WHEN @ToDate IS NULL THEN NULL ELSE DATEADD(DAY, 1, @ToDate) END;

    SELECT
        (
            SELECT COUNT(*)
            FROM dms.Documents
            WHERE (@UserId IS NULL OR iUploadedBy = @UserId)
              AND (@FromDate IS NULL OR dtCreatedDate >= @FromDate)
              AND (@ToDate   IS NULL OR dtCreatedDate < @ToDateExclusive)
        ) AS TotalDocuments,

        (
            SELECT ISNULL(SUM(dFileSize), 0)
            FROM dms.Documents
            WHERE (@UserId IS NULL OR iUploadedBy = @UserId)
              AND (@FromDate IS NULL OR dtCreatedDate >= @FromDate)
              AND (@ToDate   IS NULL OR dtCreatedDate < @ToDateExclusive)
        ) AS StorageUsedBytes,

        (
            SELECT COUNT(*)
            FROM dms.Documents
            WHERE bIsDeleted = 0
              AND (@UserId IS NULL OR iUploadedBy = @UserId)
              AND (@FromDate IS NULL OR dtCreatedDate >= @FromDate)
              AND (@ToDate   IS NULL OR dtCreatedDate < @ToDateExclusive)
        ) AS ActiveDocuments,

        (
            SELECT COUNT(*)
            FROM [dms].[DeedRegister]
            WHERE (@UserId IS NULL OR iCreatedBy = @UserId)
              AND (@FromDate IS NULL OR dtCreated >= @FromDate)
              AND (@ToDate   IS NULL OR dtCreated < @ToDateExclusive)
        ) AS DeedRegister,

        (
            SELECT COUNT(*)
            FROM master.Category
            WHERE bIsActive = 1
        ) AS Categories,

        (
            SELECT COUNT(*)
            FROM dms.Documents
            WHERE (@UserId IS NULL OR iUploadedBy = @UserId)
              AND CAST(dtCreatedDate AS DATE) = CAST(GETDATE() AS DATE)
        ) AS PresentToday,

        JSON_QUERY((
            SELECT
                s.sStatus,
                COUNT(d.iDocId) AS TotalDocuments
            FROM master.Status s
            LEFT JOIN dms.Documents d
                ON s.iStatusId = d.iStatusId
               AND (@UserId IS NULL OR d.iUploadedBy = @UserId)
               AND (@FromDate IS NULL OR d.dtCreatedDate >= @FromDate)
               AND (@ToDate   IS NULL OR d.dtCreatedDate < @ToDateExclusive)
            GROUP BY s.sStatus
            FOR JSON PATH
        )) AS StatusWiseDocuments,

        JSON_QUERY((
            SELECT
                ft.sFileType,
                COUNT(d.iDocId) AS TotalDocuments
            FROM dms.Documents d
            INNER JOIN master.FileType ft ON d.iFileTypeId = ft.iFileTypeId
            WHERE (@UserId IS NULL OR d.iUploadedBy = @UserId)
              AND (@FromDate IS NULL OR d.dtCreatedDate >= @FromDate)
              AND (@ToDate   IS NULL OR d.dtCreatedDate < @ToDateExclusive)
            GROUP BY ft.sFileType
            ORDER BY TotalDocuments DESC
            FOR JSON PATH
        )) AS FileTypeWiseCount,

        JSON_QUERY((
            SELECT
                ft.sFileType,
                SUM(d.dFileSize) AS TotalSize
            FROM dms.Documents d
            INNER JOIN master.FileType ft ON d.iFileTypeId = ft.iFileTypeId
            WHERE (@UserId IS NULL OR d.iUploadedBy = @UserId)
              AND (@FromDate IS NULL OR d.dtCreatedDate >= @FromDate)
              AND (@ToDate   IS NULL OR d.dtCreatedDate < @ToDateExclusive)
            GROUP BY ft.sFileType
            ORDER BY TotalSize DESC
            FOR JSON PATH
        )) AS FileTypeWiseSize,

        JSON_QUERY((
            SELECT
                DATENAME(MONTH, dtCreatedDate) + ' ' + RIGHT(CAST(YEAR(dtCreatedDate) AS VARCHAR(4)), 2) AS [Month],
                YEAR(dtCreatedDate)  AS YearNo,
                MONTH(dtCreatedDate) AS MonthNo,
                COUNT(iDocId)   AS TotalUploads
            FROM dms.Documents
            WHERE
                (@UserId IS NULL OR iUploadedBy = @UserId)
                AND (@FromDate IS NULL OR dtCreatedDate >= @FromDate)
                AND (@ToDate   IS NULL OR dtCreatedDate < @ToDateExclusive)
                AND dtCreatedDate >= DATEADD(MONTH, -11, GETDATE())
            GROUP BY
                YEAR(dtCreatedDate),
                MONTH(dtCreatedDate),
                DATENAME(MONTH, dtCreatedDate)
            ORDER BY
                YearNo,
                MonthNo
            FOR JSON PATH
        )) AS MonthWiseUploads,

        JSON_QUERY((
            SELECT
                r.sRoleName,
                COUNT(d.iDocId) AS TotalUploads
            FROM dms.Documents d
            INNER JOIN master.[User] u ON u.iUserId = d.iUploadedBy
            INNER JOIN master.[Role] r ON r.iRoleId = u.iRoleId
            WHERE (@UserId IS NULL OR d.iUploadedBy = @UserId)
              AND (@FromDate IS NULL OR d.dtCreatedDate >= @FromDate)
              AND (@ToDate   IS NULL OR d.dtCreatedDate < @ToDateExclusive)
            GROUP BY r.sRoleName
            ORDER BY TotalUploads DESC
            FOR JSON PATH
        )) AS UploadsByStaff

    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_DeptAdmin_AssignDeptChecker]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_DeptAdmin_AssignDeptChecker]
    @iDocId INT,
    @iDeptCheckerUserId INT,
    @iAdminUserId INT,
    @sRemarks NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;

    BEGIN TRY
        DECLARE @UnderDeptReviewStatusId INT;
        SELECT TOP 1 @UnderDeptReviewStatusId = iStatusId 
        FROM [master].[Status] 
        WHERE sStatus = 'Under Department Review' OR sStatusCode = 'UNDER_DEPT_REVIEW';

        UPDATE [dms].[Documents]
        SET iAssignedCheckerId = @iDeptCheckerUserId,
            sDigitizationStatus = 'Under Department Review',
            iStatusId = ISNULL(@UnderDeptReviewStatusId, 23),
            dtClaimedAt = SYSDATETIMEOFFSET(),
            dtUpdatedAt = SYSDATETIMEOFFSET()
        WHERE iDocId = @iDocId;

        DECLARE @RowsAffected INT = @@ROWCOUNT;

        IF @RowsAffected > 0
        BEGIN
            -- Log Status History (Supports both PascalCase and snake_case table names)
            IF OBJECT_ID(N'[dms].[DigitizationStatusHistory]', N'U') IS NOT NULL
            BEGIN
                INSERT INTO [dms].[DigitizationStatusHistory] (
                    iDocId, iBatchId, sPreviousStatus, sNewStatus, iActedByUserId, sRoleName, sRemarks, dtCreatedAt
                )
                SELECT 
                    @iDocId, iBatchId, 'Pending Department Check', 'Under Department Review', @iAdminUserId, 'Department Admin', ISNULL(@sRemarks, 'Assigned to Department Checker for Level-2 QC'), SYSDATETIMEOFFSET()
                FROM [dms].[Documents]
                WHERE iDocId = @iDocId;
            END
            ELSE IF OBJECT_ID(N'[dms].[digitization_status_history]', N'U') IS NOT NULL
            BEGIN
                INSERT INTO [dms].[digitization_status_history] (
                    iDocId, iBatchId, sPreviousStatus, sNewStatus, iActedByUserId, sRoleName, sRemarks, dtCreatedAt
                )
                SELECT 
                    @iDocId, iBatchId, 'Pending Department Check', 'Under Department Review', @iAdminUserId, 'Department Admin', ISNULL(@sRemarks, 'Assigned to Department Checker for Level-2 QC'), SYSDATETIMEOFFSET()
                FROM [dms].[Documents]
                WHERE iDocId = @iDocId;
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
/****** Object:  StoredProcedure [dms].[sp_DeptAdmin_GetDepartmentCheckers]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dms].[sp_DeptAdmin_GetDepartmentCheckers]
    @iDepartmentId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        u.iUserId AS id,
        u.sFullName AS fullName,
        u.sEmail AS email,
        r.sRoleName AS roleName,
        d.sDepartmentName AS departmentName
    FROM [master].[User] u
    INNER JOIN [master].[Role] r ON u.iRoleId = r.iRoleId
    LEFT JOIN [master].[Department] d ON u.iDepartmentId = d.iDepartmentId
    WHERE ( r.sRoleName LIKE '%Department Checker%' OR u.iRoleId = 5)
      AND u.bIsActive = 1
      AND (@iDepartmentId IS NULL OR u.iDepartmentId = @iDepartmentId)
    ORDER BY u.sFullName;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_DeptAdmin_GetPendingQueuePaged]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_DeptAdmin_GetPendingQueuePaged]
    @iPage INT = 1,
    @iPageSize INT = 20,
    @iDepartmentId INT = NULL,
    @sSearchText NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Offset INT = (@iPage - 1) * @iPageSize;

    SELECT 
        d.iDocId,
        d.sDocTitle,
        d.sFileName,
        d.dFileSize,
        d.sMimeType,
        d.sFilePath,
        d.iBatchId,
        b.sBatchNumber,
        d.iDepartmentId,
        dept.sDepartmentName,
        d.iExpectedPageCount,
        d.iScannedPageCount,
        d.iStatusId,
        ISNULL(st.sStatus, ISNULL(d.sDigitizationStatus, 'Pending Department Check')) AS sStatus,
        d.iAssignedCheckerId,
        uAssigned.sFullName AS sAssignedCheckerName,
        d.dtClaimedAt,
        d.iUploadedBy AS iScannedByUserId,
        uScanned.sFullName AS sScannedByUserName,
        d.dtCreatedDate AS dtScannedAt,
        d.dtUpdatedAt,

        COUNT(*) OVER() AS TotalCount

    FROM [dms].[Documents] d

    LEFT JOIN [dms].[DigitizationBatches] b
        ON d.iBatchId = b.iBatchId

    LEFT JOIN [master].[Department] dept
        ON d.iDepartmentId = dept.iDepartmentId

    LEFT JOIN [master].[User] uScanned
        ON d.iUploadedBy = uScanned.iUserId

    LEFT JOIN [master].[User] uAssigned
        ON d.iAssignedCheckerId = uAssigned.iUserId

    LEFT JOIN [master].[Status] st
        ON d.iStatusId = st.iStatusId

    WHERE (d.sDigitizationStatus = 'Pending Department Check' OR d.iStatusId = 22 OR st.sStatusCode = 'PENDING_DEPT_CHECK')
      AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
      AND d.bIsActive = 1
      AND (@iDepartmentId IS NULL OR d.iDepartmentId = @iDepartmentId)
      AND (
            @sSearchText IS NULL
            OR d.sDocTitle LIKE '%' + @sSearchText + '%'
            OR d.sFileName LIKE '%' + @sSearchText + '%'
            OR b.sBatchNumber LIKE '%' + @sSearchText + '%'
          )

    ORDER BY d.dtUpdatedAt DESC

    OFFSET @Offset ROWS
    FETCH NEXT @iPageSize ROWS ONLY

    FOR JSON PATH;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_DeptChecker_GetMyQueuePaged]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_DeptChecker_GetMyQueuePaged]
    @iCheckerUserId INT,
    @iPage          INT           = 1,
    @iPageSize      INT           = 20,
    @sSearchText    NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Offset INT = (@iPage - 1) * @iPageSize;

    SELECT
        d.iDocId,
        d.sDocTitle,
        d.sFileName,
        d.dFileSize,
        d.sMimeType,
        d.sFilePath,
        d.iBatchId,
        b.sBatchNumber,
        d.iDepartmentId,
        dept.sDepartmentName,
        d.iExpectedPageCount,
        d.iScannedPageCount,
        d.iStatusId,
        ISNULL(st.sStatus, ISNULL(d.sDigitizationStatus, 'Under Department Review')) AS sStatus,
        d.iAssignedCheckerId,
        d.dtClaimedAt,
        d.iUploadedBy                  AS iScannedByUserId,
        uScanned.sFullName             AS sScannedByUserName,
        d.dtCreatedDate                AS dtScannedAt,
        d.dtUpdatedAt,
        COUNT(*) OVER ()               AS TotalCount
    FROM  [dms].[Documents] d
    LEFT  JOIN [dms].[DigitizationBatches]  b     ON d.iBatchId       = b.iBatchId
    LEFT  JOIN [master].[Department]        dept  ON d.iDepartmentId  = dept.iDepartmentId
    LEFT  JOIN [master].[User]              uScanned ON d.iUploadedBy = uScanned.iUserId
    LEFT  JOIN [master].[Status]            st    ON d.iStatusId      = st.iStatusId
    WHERE d.iAssignedCheckerId = @iCheckerUserId
      AND (
            d.sDigitizationStatus = 'Under Department Review'
            OR d.iStatusId = 23
            OR st.sStatusCode = 'UNDER_DEPT_REVIEW'
          )
      AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
      AND d.bIsActive = 1
      AND (
            @sSearchText IS NULL
            OR d.sDocTitle  LIKE '%' + @sSearchText + '%'
            OR d.sFileName  LIKE '%' + @sSearchText + '%'
            OR b.sBatchNumber LIKE '%' + @sSearchText + '%'
          )
    ORDER BY d.dtClaimedAt DESC
    OFFSET @Offset ROWS
    FETCH NEXT @iPageSize ROWS ONLY
    FOR JSON PATH;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_DeptChecker_ReviewDocument]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_DeptChecker_ReviewDocument]
    @iDocId         INT,
    @iCheckerUserId INT,
    @sAction        NVARCHAR(20),   -- 'Approve' | 'Reject' | 'SendBack'
    @sRemarks       NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;

    BEGIN TRY
        -- Validate action
        IF @sAction NOT IN ('Approve', 'Reject', 'SendBack')
        BEGIN
            RAISERROR('Invalid action. Must be Approve, Reject, or SendBack.', 16, 1);
            RETURN;
        END

        -- Verify document is assigned to this checker
        IF NOT EXISTS (
            SELECT 1 FROM [dms].[Documents]
            WHERE iDocId = @iDocId
              AND iAssignedCheckerId = @iCheckerUserId
              AND (sDigitizationStatus = 'Under Department Review' OR iStatusId = 23)
              AND (bIsDeleted = 0 OR bIsDeleted IS NULL)
        )
        BEGIN
            RAISERROR('Document not found, not assigned to you, or not in reviewable state.', 16, 1);
            RETURN;
        END

        DECLARE @sPreviousStatus NVARCHAR(100) = 'Under Department Review';
        DECLARE @sNewStatus      NVARCHAR(100);
        DECLARE @iNewStatusId    INT;

        IF @sAction = 'Approve'
        BEGIN
            SET @sNewStatus = 'Approved';
            SELECT TOP 1 @iNewStatusId = iStatusId FROM [master].[Status]
            WHERE sStatus = 'Approved' OR sStatusCode = 'APPROVED';
        END
        ELSE IF @sAction = 'Reject'
        BEGIN
            SET @sNewStatus = 'Rejected';
            SELECT TOP 1 @iNewStatusId = iStatusId FROM [master].[Status]
            WHERE sStatus = 'Rejected' OR sStatusCode = 'REJECTED';
        END
        ELSE -- SendBack
        BEGIN
            SET @sNewStatus = 'Pending Agency Check';
            SELECT TOP 1 @iNewStatusId = iStatusId FROM [master].[Status]
            WHERE sStatus = 'Pending Agency Check' OR sStatusCode = 'PENDING_AGENCY_CHECK';
        END

        -- Update document
        UPDATE [dms].[Documents]
        SET sDigitizationStatus = @sNewStatus,
            iStatusId           = ISNULL(@iNewStatusId, iStatusId),
            -- Clear assignment on SendBack so Agency Checker can re-process
            iAssignedCheckerId  = CASE WHEN @sAction = 'SendBack' THEN NULL ELSE iAssignedCheckerId END,
            dtClaimedAt         = CASE WHEN @sAction = 'SendBack' THEN NULL ELSE dtClaimedAt END,
            dtUpdatedAt         = SYSDATETIMEOFFSET()
        WHERE iDocId = @iDocId;

        DECLARE @RowsAffected INT = @@ROWCOUNT;

        IF @RowsAffected > 0
        BEGIN
            INSERT INTO [dms].[DigitizationStatusHistory] (
                iDocId, iBatchId, sPreviousStatus, sNewStatus,
                iActedByUserId, sRoleName, sRemarks, dtCreatedAt
            )
            SELECT
                @iDocId,
                d.iBatchId,
                @sPreviousStatus,
                @sNewStatus,
                @iCheckerUserId,
                'Department Checker',
                ISNULL(@sRemarks, 'Level-2 QC: ' + @sAction + ' by Department Checker'),
                SYSDATETIMEOFFSET()
            FROM [dms].[Documents] d
            WHERE d.iDocId = @iDocId;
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
/****** Object:  StoredProcedure [dms].[sp_document_get_by_id]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_document_get_by_id]
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        d.iDocId,
        d.sDocTitle,
        d.sDocTitlePa,
        d.sFileName,
        d.sFileExtension,
        d.dFileSize,
        d.sMimeType,
        d.sStorageKey,
        d.sEncryptionKeyId,
        d.iCategoryId,
        d.iDepartmentId,
        d.iZoneId,
        d.iWardId,
        d.iUploadedBy,
        d.iAssignedCheckerId,
        d.sDescription,
        d.sExtractedText,
        d.sOCRLanguage,
        d.dOCRConfidence,
        d.sAIClassification,
        d.dAIConfidence,
        d.iStatusId,
        ISNULL(d.sDigitizationStatus, st.sStatus) AS sDigitizationStatus,
        d.sFileHash,
        d.iTotalPages,
        d.iExpectedPageCount,
        d.iProcessedPages,
        d.iScannedPageCount,
        d.bIsDeleted,
        d.dtDeletedAt,
        d.iDeletedBy,
        d.dtRetentionExpiresAt,
        d.iVersion,
        d.dtCreatedDate,
        d.dtUpdatedAt
    FROM [dms].[Documents] d
    LEFT JOIN [master].[Status] st ON d.iStatusId = st.iStatusId
    WHERE d.iDocId = @id;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_Document_Index_Insert]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

-- ----------------------------------------------------------------------------
-- 1. Refactor [dms].[sp_Document_Index_Insert]
--    RULE: Supervisor ONLY creates DocumentIndex. NEVER insert into Documents.
-- ----------------------------------------------------------------------------
CREATE   PROCEDURE [dms].[sp_Document_Index_Insert]
    @sFileNumber NVARCHAR(100),
    @sFileName NVARCHAR(500),
    @iDepartmentId INT,
    @iCategoryId INT,
    @iCreatedBy INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Validate uniqueness of active sFileNumber
        IF EXISTS (SELECT 1 FROM [dms].[DocumentIndex] WHERE [sFileNumber] = @sFileNumber AND [bIsActive] = 1)
        BEGIN
            THROW 50001, 'File Number already exists in DocumentIndex.', 1;
        END

        INSERT INTO [dms].[DocumentIndex]
        (
            [sFileNumber],
            [sFileName],
            [iYear],
            [dtDocReceivedDate],
            [dtCreatedDate],
            [iDepartmentId],
            [iCategoryId],
            [iCreatedBy],
            [bIsActive]
        )
        VALUES
        (
            @sFileNumber,
            @sFileName,
            YEAR(GETDATE()),
            SYSDATETIMEOFFSET(),
            SYSDATETIMEOFFSET(),
            @iDepartmentId,
            @iCategoryId,
            @iCreatedBy,
            1
        );

        DECLARE @iDocIndexId INT = SCOPE_IDENTITY();

        COMMIT TRANSACTION;

        SELECT
            @iDocIndexId AS iDocIndexId,
            @sFileNumber AS sFileNumber,
            200 AS StatusCode,
            'Physical DocumentIndex record created successfully.' AS Message;

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO
/****** Object:  StoredProcedure [dms].[sp_document_insert]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dms].[sp_document_insert]
    @sFileNumber NVARCHAR(500),
    @title NVARCHAR(500),
    @titlePa NVARCHAR(500) = NULL,
    @originalFileName NVARCHAR(500) = NULL,
    @fileExtension NVARCHAR(20),
    @fileSizeBytes BIGINT,
    @mimeType NVARCHAR(100),
    @storageKey NVARCHAR(1000),
    @encryptionKeyId NVARCHAR(100) = NULL,

    @zoneId INT,
    @wardId INT = NULL,
    @uploadedBy INT,

    @description NVARCHAR(MAX) = NULL,
    @extractedText NVARCHAR(MAX) = NULL,
    @ocrLanguage NVARCHAR(20) = NULL,
    @ocrConfidence DECIMAL(5,2) = NULL,
    @aiClassification NVARCHAR(200) = NULL,
    @aiConfidence DECIMAL(5,2) = NULL,

    @statusId INT,
    @fileHash NVARCHAR(64) = NULL,
    @fileTypeId INT,
    @filePath NVARCHAR(1000),

    @totalPages INT = NULL,
    @processedPages INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -------------------------------------------------------
    -- 1. Validate File Number from DocumentIndex
    -------------------------------------------------------
    IF NOT EXISTS
    (
        SELECT 1
        FROM [dms].[DocumentIndex]
        WHERE [sFileNumber] = @sFileNumber
          AND [bIsActive] = 1
    )
    BEGIN
        SELECT
            400 AS StatusCode,
            'File Number Not Found.' AS Message;

        RETURN;
    END;


    -------------------------------------------------------
    -- 2. Insert Document
    --    DocumentIndex fields are fetched using File Number
    -------------------------------------------------------
    INSERT INTO [dms].[Documents]
    (
        [sFileNumber],
        [sDocTitle],
        [sDocTitlePa],
        [sFileName],
        [sOriginalFileName],
        [sFileExtension],
        [dFileSize],
        [sMimeType],
        [sStorageKey],
        [sEncryptionKeyId],

        [iCategoryId],
        [iDepartmentId],

        [iZoneId],
        [iWardId],
        [iUploadedBy],

        [sDescription],
        [sExtractedText],
        [sOCRLanguage],
        [dOCRConfidence],
        [sAIClassification],
        [dAIConfidence],

        [iStatusId],
        [sFileHash],

        [iVersion],
        [bIsDeleted],
        [dtCreatedDate],
        [iCreatedBy],
        [dtUpdatedAt],

        [iFileTypeId],
        [sFilePath],
        [bIsActive],

        [iBatchId],
        [sDigitizationStatus],
        [iExpectedPageCount],
        [iScannedPageCount],

        [iTotalPages],
        [iProcessedPages]
    )
    SELECT
        DI.[sFileNumber],
        @title,
        @titlePa,
        DI.[sFileName],
        @originalFileName,
        @fileExtension,
        @fileSizeBytes,
        @mimeType,
        @storageKey,
        @encryptionKeyId,

        DI.[iCategoryId],
        DI.[iDepartmentId],

        @zoneId,
        @wardId,
        @uploadedBy,

        @description,
        @extractedText,
        @ocrLanguage,
        @ocrConfidence,
        @aiClassification,
        @aiConfidence,

        @statusId,
        @fileHash,

        1,
        0,
        SYSDATETIME(),
        DI.[iCreatedBy],
        SYSDATETIME(),

        @fileTypeId,
        @filePath,
        1,

        NULL,
        'Pending Agency Check',
        0,
        0,

        ISNULL(@totalPages, 1),
        ISNULL(@processedPages, 1)

    FROM [dms].[DocumentIndex] DI
    WHERE DI.[sFileNumber] = @sFileNumber
      AND DI.[bIsActive] = 1;


    -------------------------------------------------------
    -- 3. Success Response
    -------------------------------------------------------
    SELECT
        SCOPE_IDENTITY() AS iDocId,
        @sFileNumber AS sFileNumber,
        200 AS StatusCode,
        'Document inserted successfully.' AS Message;

END
GO
/****** Object:  StoredProcedure [dms].[sp_DocumentIndex_GetSuggestions]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [dms].[sp_DocumentIndex_GetSuggestions]
    @sSearchTerm NVARCHAR(100) = NULL,
    @iTop INT = 10
AS
BEGIN
    SET NOCOUNT ON;

    SET @iTop = ISNULL(@iTop, 10);
    IF @iTop < 1 SET @iTop = 10;
    IF @iTop > 50 SET @iTop = 50;

    SELECT TOP (@iTop)
        idx.[iDocIndexId],
        idx.[sFileNumber],
        idx.[sFileName],
        idx.[iYear],
        idx.[iDepartmentId],
        ISNULL(d.[sDepartmentName], 'Dept #' + CAST(idx.[iDepartmentId] AS NVARCHAR)) AS [sDepartmentName],
        idx.[iCategoryId],
        ISNULL(c.[sCategoryName], 'Cat #' + CAST(idx.[iCategoryId] AS NVARCHAR)) AS [sCategoryName],
        idx.[dtDocReceivedDate]
    FROM [dms].[DocumentIndex] idx
    LEFT JOIN [master].[Department] d ON idx.[iDepartmentId] = d.[iDepartmentId]
    LEFT JOIN [master].[Category] c ON idx.[iCategoryId] = c.[iCategoryId]
    WHERE idx.[bIsActive] = 1
      AND (
            @sSearchTerm IS NULL
            OR LTRIM(RTRIM(@sSearchTerm)) = ''
            OR idx.[sFileNumber] LIKE '%' + @sSearchTerm + '%'
            OR idx.[sFileName] LIKE '%' + @sSearchTerm + '%'
          )
      -- Exclude files that already have an active digital document uploaded
      AND NOT EXISTS (
          SELECT 1 
          FROM [dms].[Documents] doc 
          WHERE doc.[sFileNumber] = idx.[sFileNumber] 
            AND doc.[bIsDeleted] = 0
      )
    ORDER BY idx.[dtCreatedDate] DESC;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_DocumentIndex_UpdateReturnDate]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE   PROCEDURE [dms].[sp_DocumentIndex_UpdateReturnDate]
    @iDocIndexId     INT,
    @dtDocReturnDate DATETIMEOFFSET,
    @iUpdatedBy      INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @dtReceivedDate DATETIMEOFFSET;

    SELECT @dtReceivedDate = [dtDocReceivedDate]
    FROM [dms].[DocumentIndex]
    WHERE [iDocIndexId] = @iDocIndexId AND [bIsActive] = 1;

    IF @dtReceivedDate IS NULL
    BEGIN
        THROW 50002, 'Document index record not found or inactive.', 1;
    END

    IF @dtDocReturnDate < @dtReceivedDate
    BEGIN
        THROW 50003, 'Return Date cannot be earlier than Document Received Date.', 1;
    END

    UPDATE [dms].[DocumentIndex]
    SET
        [dtDocReturnDate] = @dtDocReturnDate,
        [iUpdatedBy]      = @iUpdatedBy,
        [dtUpdatedDate]   = SYSDATETIMEOFFSET()
    WHERE [iDocIndexId] = @iDocIndexId
      AND [bIsActive]   = 1;

    SELECT @@ROWCOUNT AS RowsAffected;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_DocumentSaveAIOCRResult]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dms].[sp_DocumentSaveAIOCRResult]
(
    @iDocumentId INT,
    @sExtractedText NVARCHAR(MAX) = NULL,
    @sOCRLanguage NVARCHAR(500) = NULL,
    @dOCRConfidence DECIMAL(5,2) = NULL,
    @sAIClassification NVARCHAR(200) = NULL,
    @dAIConfidence DECIMAL(5,2) = NULL,
    @sTags NVARCHAR(MAX) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Check Document Exists
    IF NOT EXISTS
    (
        SELECT 1
        FROM [dms].[Documents]
        WHERE iDocId = @iDocumentId
    )
    BEGIN
        SELECT
            404 AS StatusCode,
            'Document not found.' AS Message;
        RETURN;
    END;

    -- Update OCR & AI Details
    UPDATE [dms].[Documents]
    SET
        sExtractedText    = ISNULL(@sExtractedText, sExtractedText),
        sOCRLanguage      = ISNULL(@sOCRLanguage, sOCRLanguage),
        dOCRConfidence    = ISNULL(@dOCRConfidence, dOCRConfidence),
        sAIClassification = ISNULL(@sAIClassification, sAIClassification),
        dAIConfidence     = ISNULL(@dAIConfidence, dAIConfidence),
        dtUpdatedAt       = SYSDATETIME()
    WHERE iDocId = @iDocumentId;

    DECLARE @TagCount INT = 0;

    -- Insert Tags
    IF @sTags IS NOT NULL
       AND LTRIM(RTRIM(@sTags)) <> ''
    BEGIN
        INSERT INTO [dms].[DocumentTags]
        (
            iDocId,
            sTagName,
            dtCreatedDate
        )
        SELECT DISTINCT
            @iDocumentId,
            LTRIM(RTRIM(value)),
            SYSDATETIME()
        FROM STRING_SPLIT(@sTags, ',')
        WHERE LTRIM(RTRIM(value)) <> ''
          AND NOT EXISTS
          (
              SELECT 1
              FROM [dms].[DocumentTags] T
              WHERE T.iDocId = @iDocumentId
                AND T.sTagName = LTRIM(RTRIM(value))
          );

        SET @TagCount = @@ROWCOUNT;
    END;

    SELECT
        200 AS StatusCode,
        'OCR and AI result saved successfully.' AS Message,
        @iDocumentId AS DocumentId,
        @TagCount AS TagsInserted;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_DocumentUpdate]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE   PROCEDURE [dms].[sp_DocumentUpdate]
(
    @id INT,
    @title NVARCHAR(200),
    @titlePa NVARCHAR(200) = NULL,
    @fileName NVARCHAR(500),
    @originalFileName NVARCHAR(500),
    @fileExtension NVARCHAR(20),
    @fileSize DECIMAL(10,2),
    @mimeType NVARCHAR(100),
    @fileHash NVARCHAR(128) = NULL,
    @storageKey NVARCHAR(1000),
    @encryptionKeyId NVARCHAR(100) = NULL,
    @categoryId INT = NULL,
    @departmentId INT,
    @zoneId INT,
    @wardId INT = NULL,
    @description NVARCHAR(MAX) = NULL,
    @extractedText NVARCHAR(MAX) = NULL,
    @ocrLanguage NVARCHAR(20) = NULL,
    @ocrConfidence DECIMAL(5,2) = NULL,
    @aiClassification NVARCHAR(200) = NULL,
    @aiConfidence DECIMAL(5,2) = NULL,
    @statusId INT,
    @fileTypeId INT,
    @filePath NVARCHAR(1000),
    @updatedBy INT,
    @isActive BIT,
    @version INT
)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[Documents]
    SET
        sDocTitle          = @title,
        sDocTitlePa        = @titlePa,
        sFileName          = @fileName,
        sOriginalFileName  = @originalFileName,
        sFileExtension     = @fileExtension,
        dFileSize          = @fileSize,
        sMimeType          = @mimeType,
        sFileHash          = @fileHash,
        sStorageKey        = @storageKey,
        sEncryptionKeyId   = @encryptionKeyId,
        iCategoryId        = @categoryId,
        iDepartmentId      = @departmentId,
        iZoneId            = @zoneId,
        iWardId            = @wardId,
        sDescription       = @description,
        sExtractedText     = @extractedText,
        sOCRLanguage       = @ocrLanguage,
        dOCRConfidence     = @ocrConfidence,
        sAIClassification  = @aiClassification,
        dAIConfidence      = @aiConfidence,
        iStatusId          = @statusId,
        iFileTypeId        = @fileTypeId,
        sFilePath          = @filePath,
        bIsActive          = @isActive,
        iUpdatedBy         = @updatedBy,
        iVersion           = iVersion + 1,
        dtUpdatedAt        = SYSDATETIME()
    WHERE iDocId = @id
      AND iVersion = @version;

    SELECT @@ROWCOUNT AS RowsAffected;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_GetDashboardCounts_DocIndex]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

--execute [dms].[sp_GetDashboardCounts_DocIndex] @iId = null;
 CREATE PROCEDURE [dms].[sp_GetDashboardCounts_DocIndex]
    @iId INT = NULL

AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TodayStart DATETIME2 = CAST(CAST(GETDATE() AS DATE) AS DATETIME2);

    SELECT
        COUNT(*) AS TotalIndexes,
        SUM(CASE WHEN [dtCreatedDate] >= @TodayStart THEN 1 ELSE 0 END) AS TodayIndexes,
        SUM(CASE WHEN [dtDocReturnDate] IS NOT NULL THEN 1 ELSE 0 END) AS ReturnedCount,
        SUM(CASE WHEN [dtDocReturnDate] IS NULL THEN 1 ELSE 0 END) AS PendingReturnCount
    FROM [dms].[DocumentIndex]
    WHERE [bIsActive] = 1;
END;


GO
/****** Object:  StoredProcedure [dms].[sp_GetDeedRegister]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO


CREATE   PROCEDURE [dms].[sp_GetDeedRegister]
(
    @iId INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        iDeedId,
        sDeedNo,
        sDeedType,
        sOwnerName
    FROM [dms].[DeedRegister]
    WHERE bIsActive = 1
      AND (@iId IS NULL OR iDeedId = @iId);
END;
GO
/****** Object:  StoredProcedure [dms].[sp_GetDocumentRegister]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_GetDocumentRegister]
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
    @PageSize             INT = 100
)
AS
BEGIN
    SET NOCOUNT ON;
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
        u.sFullName AS sUploaderName
    FROM dms.Documents d
    LEFT JOIN master.Status s
        ON d.iStatusId = s.iStatusId
    LEFT JOIN master.Category c
        ON d.iCategoryId = c.iCategoryId
    LEFT JOIN master.[User] u 
        ON d.iUploadedBy = u.iUserId
    WHERE
        d.bIsActive = 1
        AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        AND (@iUserId IS NULL OR d.iUploadedBy = @iUserId)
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
/****** Object:  StoredProcedure [dms].[sp_GetDocumentViewAction]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
--exec [dms].[sp_GetDocumentViewAction] @iId=1;

CREATE   PROCEDURE [dms].[sp_GetDocumentViewAction]
(
    @iId INT
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        iDocId,
        sDocTitle,
        sDocTitlePa,
        sFileName,
        sOriginalFileName,
        sFileExtension,
        dFileSize,
        sMimeType,
        sStorageKey,
        sEncryptionKeyId,
        iCategoryId,
        iDepartmentId,
        iZoneId,
        iWardId,
        iUploadedBy,
        sDescription,
        sExtractedText,
        sOCRLanguage,
        dOCRConfidence,
        sAIClassification,
        dAIConfidence,
        iStatusId,
        bIsDeleted,
        dtDeletedAt,
        iDeletedBy,
        dtRetentionExpiresAt,
        iVersion,
        dtCreatedDate,
        iUpdatedBy,
        dtUpdatedAt
    FROM [dms].[Documents]
    WHERE iDocId = @iId;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_GetSupervisorDashboardCounts]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dms].[sp_GetSupervisorDashboardCounts]
    @iId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TodayStart DATETIME2 = CAST(CAST(GETDATE() AS DATE) AS DATETIME2);

    SELECT
        COUNT(*) AS TotalIndexes,
        ISNULL(SUM(CASE WHEN [dtCreatedDate] >= @TodayStart THEN 1 ELSE 0 END), 0) AS TodayIndexes,
        ISNULL(SUM(CASE WHEN [dtDocReturnDate] IS NOT NULL THEN 1 ELSE 0 END), 0) AS ReturnedCount,
        ISNULL(SUM(CASE WHEN [dtDocReturnDate] IS NULL THEN 1 ELSE 0 END), 0) AS PendingReturnCount
    FROM [dms].[DocumentIndex]
    WHERE [bIsActive] = 1;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_GetSupervisorList]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dms].[sp_GetSupervisorList]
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
        COUNT(1) OVER() AS TotalCount,  -- Added for grid pagination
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
/****** Object:  StoredProcedure [dms].[sp_MakerGetCategoryDistribution]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dms].[sp_MakerGetCategoryDistribution]
    @iMakerUserId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        ISNULL(c.sCategoryName, 'General') AS CategoryName,
        COUNT(d.iDocId) AS DocumentCount
    FROM [dms].[Documents] d
    LEFT JOIN [master].[Category] c ON d.iCategoryId = c.iCategoryId
    WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
      AND d.bIsActive = 1
      AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
    GROUP BY ISNULL(c.sCategoryName, 'General')
    ORDER BY DocumentCount DESC
    FOR JSON PATH;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_MakerGetDashboardCounts]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [dms].[sp_MakerGetDashboardCounts]
    @iMakerUserId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TodayStart DATETIMEOFFSET =
        CAST(CAST(SYSDATETIMEOFFSET() AS DATE) AS DATETIMEOFFSET);

    SELECT
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS MyTotalUploaded,

        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND d.dtCreatedDate >= @TodayStart
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS UploadedByMeToday,
        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            WHERE d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS TotalUploadedAllMakers,

        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (s.sStatus IN ('Pending Agency Check', 'Under Agency Review') OR d.sDigitizationStatus IN ('Pending Agency Check', 'Under Agency Review'))
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS PendingAtChecker,

        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (s.sStatus IN ('Pending Department Check', 'Approved', 'Under Department Review') OR d.sDigitizationStatus IN ('Pending Department Check', 'Approved', 'Under Department Review'))
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS ApprovedCount,

        (
            SELECT COUNT(*)
            FROM [dms].[Documents] d
            LEFT JOIN [master].[Status] s ON d.iStatusId = s.iStatusId
            WHERE (@iMakerUserId IS NULL OR d.iCreatedBy = @iMakerUserId OR d.iUploadedBy = @iMakerUserId)
              AND (s.sStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected') OR d.sDigitizationStatus IN ('Agency Rejected', 'Department Rejected', 'Rejected'))
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS RejectedCount

    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
END;
GO
/****** Object:  StoredProcedure [dms].[sp_ocr_update_document_result]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE PROCEDURE [dms].[sp_ocr_update_document_result]
    @documentId INT,
    @extractedText NVARCHAR(MAX) = NULL,
    @ocrLanguage NVARCHAR(50) = NULL,
    @ocrConfidence DECIMAL(5,2) = NULL,
    @aiClassification NVARCHAR(200) = NULL,
    @aiConfidence DECIMAL(5,2) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[Documents]
    SET sExtractedText    = ISNULL(@extractedText, sExtractedText),
        sOCRLanguage      = ISNULL(@ocrLanguage, sOCRLanguage),
        dOCRConfidence    = ISNULL(@ocrConfidence, dOCRConfidence),
        sAIClassification = ISNULL(@aiClassification, sAIClassification),
        dAIConfidence     = ISNULL(@aiConfidence, dAIConfidence),
        dtUpdatedAt       = SYSDATETIME()
    WHERE iDocId = @documentId;

    SELECT @@ROWCOUNT AS RowsAffected;
END
GO
/****** Object:  StoredProcedure [master].[SP_Form_Data]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
--master.SP_Form_Data @sMode ='Category',@iId=null;
CREATE PROCEDURE [master].[SP_Form_Data]
(
    @sMode VARCHAR(50),
	@iId int =null
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @sMode = 'Category'
    BEGIN
        SELECT iCategoryId, sCategoryName
        FROM master.Category
        WHERE bIsActive = 1
		Order By iCategoryId;
    END
    ELSE IF @sMode = 'FileType'
    BEGIN
        SELECT iFileTypeId, sFileType
        FROM master.FileType
        WHERE bIsActive = 1
		Order By iFileTypeId;
    END
    ELSE IF @sMode = 'Status'
    BEGIN
        SELECT iStatusId, sStatus
        FROM master.Status
        WHERE bIsActive = 1
		Order By iStatusId;
    END
	 ELSE IF @sMode = 'getRoles'
    BEGIN
        SELECT iRoleId, sRoleName
        FROM [master].[Role]
        WHERE bIsActive = 1
		Order By iRoleId;
    END

	ELSE IF @sMode = 'getDepartments'
    BEGIN
        SELECT iDepartmentId, sDepartmentName
        FROM [master].[Department]
        WHERE bIsActive = 1
		Order By iDepartmentId;
    END

	Else If @sMode = 'getZones'
	Begin
		select iZoneId,sZoneName from [master].[zone] 
		where bIsActive =1
		Order by iZoneId;
	end
	Else If @sMode = 'getWards'
	Begin
		select iWardId, sWardName, iZoneId 
		from [master].[Ward]
		where bIsActive = 1
		  and (@iId is null or iZoneId = @iId)
		Order by iWardNumber, sWardName;
	end
END;
GO
/****** Object:  StoredProcedure [master].[sp_GetUsers]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

--  userGetPaged — get paginated list of users
--EXEC [master].[sp_GetUsers] 
   --@sAction = 'userGetPaged', 
    --@izoneId = NULL, 
    --@iDepartmentId = NULL, 
    --@iRoleId = NULL, 
    --@bIsActive = 1, 
    --@sSearchText = NULL, 
    --@Offset = 0, 
    --@Limit = 10;
 
 
 
 CREATE PROCEDURE [master].[sp_GetUsers]
(
    @sAction        VARCHAR(50),
    @iId            INT = NULL,
    @sUserName      NVARCHAR(100) = NULL,
    @izoneId        INT = NULL,
    @iDepartmentId  INT = NULL,
    @iRoleId        INT = NULL,
    @bIsActive      BIT = NULL,
    @sSearchText    VARCHAR(50) = NULL,
    @Offset         INT = NULL,
    @Limit          INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    IF @sAction = 'getUsers'
    BEGIN
        SELECT
            iUserId,
            sUserName,
            sEmail,
            sPhone,
            sWhatsappNumber,
            sPasswordHash,
            sPasswordSalt,
            iRoleId,
            iDepartmentId,
            iZoneId,
            sFullName,
            sAvatarUrl,
            sLanguagePreference,
            bIsActive,
            bIsLocked,
            dtLockedUntil,
            iFailedLoginAttempts,
            dtPasswordExpiresAt,
            dtLastLogin
        FROM [master].[User]
        WHERE
            (@iId IS NOT NULL AND iUserId = @iId)
            OR
            (@sUserName IS NOT NULL AND (sUserName = @sUserName OR sEmail = @sUserName));
    END

    ELSE IF @sAction = 'userCountPaged'
    BEGIN
        SELECT COUNT(*) AS iTotalCount
        FROM [master].[User]
        WHERE (@izoneId IS NULL OR iZoneId = @izoneId)
          AND (@iDepartmentId IS NULL OR iDepartmentId = @iDepartmentId)
          AND (@iRoleId IS NULL OR iRoleId = @iRoleId)
          AND (@bIsActive IS NULL OR bIsActive = @bIsActive)
          AND (@sSearchText IS NULL
               OR sUserName LIKE '%' + @sSearchText + '%'
               OR sFullName LIKE '%' + @sSearchText + '%'
               OR sEmail LIKE '%' + @sSearchText + '%');
    END

    ELSE IF @sAction = 'userGetPaged'
    BEGIN
        SELECT
            iUserId,
            sUserName,
            sEmail,
            sPhone,
            sWhatsappNumber,
            iRoleId,
            iDepartmentId,
            iZoneId,
            sFullName,
            sAvatarUrl,
            sLanguagePreference,
            bIsActive,
            bIsLocked,
            dtLockedUntil,
            iFailedLoginAttempts,
            dtPasswordExpiresAt,
            dtLastLogin
        FROM [master].[User]
        WHERE (@izoneId IS NULL OR iZoneId = @izoneId)
          AND (@iDepartmentId IS NULL OR iDepartmentId = @iDepartmentId)
          AND (@iRoleId IS NULL OR iRoleId = @iRoleId)
          AND (@bIsActive IS NULL OR bIsActive = @bIsActive)
          AND (@sSearchText IS NULL
               OR sFullName LIKE '%' + @sSearchText + '%'
               OR sUserName LIKE '%' + @sSearchText + '%'
               OR sEmail LIKE '%' + @sSearchText + '%')
        ORDER BY sFullName
        OFFSET ISNULL(@Offset, 0) ROWS
        FETCH NEXT ISNULL(@Limit, 50) ROWS ONLY;
    END
END;
GO
/****** Object:  StoredProcedure [master].[sp_UserDeactivate]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
create PROCEDURE [master].[sp_UserDeactivate]
    @iId INT
AS
BEGIN
    UPDATE [master].[User]
    SET bIsActive = 0, dtUpdated = GETDATE()
    WHERE iUserId = @iId AND bIsActive = 1;
END;
GO
/****** Object:  StoredProcedure [master].[sp_UserInsert]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [master].[sp_UserInsert]
    @sUserName              NVARCHAR(100),
    @sEmail                 NVARCHAR(255),
    @sPhone                 NVARCHAR(20)  = NULL,
    @sWhatsappNumber        NVARCHAR(20)  = NULL,
    @sPasswordHash          NVARCHAR(500),
    @sPasswordSalt          NVARCHAR(500),
    @iRoleId                INT,
    @iDepartmentId          INT = NULL,
    @iZoneId                INT = NULL,
    @sFullName              NVARCHAR(200),
    @sAvatarUrl             NVARCHAR(500) = NULL,
    @sLanguagePreference    NVARCHAR(20),
    @dtPasswordExpiresAt    DATETIME2(7)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO [master].[User]
    (
        sUserName, sEmail, sPhone, sWhatsappNumber,
        sPasswordHash, sPasswordSalt, iRoleId, iDepartmentId, iZoneId,
        sFullName, sAvatarUrl, sLanguagePreference,
        bIsActive, bIsLocked, iFailedLoginAttempts,
        dtPasswordExpiresAt, dtCreated, dtUpdated
    )
    OUTPUT INSERTED.iUserId
    VALUES
    (
        @sUserName, @sEmail, @sPhone, @sWhatsappNumber,
        @sPasswordHash, @sPasswordSalt, @iRoleId, @iDepartmentId, @iZoneId,
        @sFullName, @sAvatarUrl, @sLanguagePreference,
        1, 0, 0,
        @dtPasswordExpiresAt, GETDATE(), GETDATE()
    );
END;
GO
/****** Object:  StoredProcedure [master].[SP_UserLogin]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE PROCEDURE [master].[SP_UserLogin]
(
    @UserName NVARCHAR(255)
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Check User Exists
    IF NOT EXISTS
    (
        SELECT 1
        FROM master.[User]
        WHERE sUserName = @UserName
           OR sEmail = @UserName
    )
    BEGIN
        SELECT
            404 AS StatusCode,
            'User not found.' AS Message;
        RETURN;
    END;

    -- Check User Active
    IF EXISTS
    (
        SELECT 1
        FROM master.[User]
        WHERE (sUserName = @UserName OR sEmail = @UserName)
          AND bIsActive = 0
    )
    BEGIN
        SELECT
            403 AS StatusCode,
            'User is inactive.' AS Message;
        RETURN;
    END;

    -- Success
    SELECT
        200 AS StatusCode,
        'Login Successful.' AS Message,
        iUserId,
        sUserName,
        sFullName,
        sEmail,
        iRoleId,
        iDepartmentId,
        iZoneId
    FROM master.[User]
    WHERE sUserName = @UserName
       OR sEmail = @UserName;
END;
GO
/****** Object:  StoredProcedure [wkf].[sp_WF_GetPendingSLA]    Script Date: 9/8/2026 3:07:43 PM ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

create PROCEDURE [wkf].[sp_WF_GetPendingSLA]
AS
BEGIN
    SELECT iDocId, iSubmittedBy, iCurrentStep, iTotalSteps,
           sStatus, dtSlaDeadline, dtCreatedDate, dtUpdatedDate
    FROM [wkf].[ApprovalRequests]
    WHERE sStatus = 'pending'
      AND dtSlaDeadline IS NOT NULL
      AND dtSlaDeadline < GETDATE()
    ORDER BY dtSlaDeadline ASC;
END;
GO
