USE [MunicipalCorporationLudhianaDB]
GO
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

-- Single unified stored procedure for all Notification Log operations
IF OBJECT_ID('[Adt].[sp_NotificationLog]', 'P') IS NOT NULL
    DROP PROCEDURE [Adt].[sp_NotificationLog];
GO

CREATE PROCEDURE [Adt].[sp_NotificationLog]
(
    @sAction            VARCHAR(50),
    @iId                INT = NULL,
    @iUserId            INT = NULL,
    @sChannel           NVARCHAR(50) = NULL,
    @sTemplateName      NVARCHAR(200) = NULL,
    @sMessageContent    NVARCHAR(MAX) = NULL,
    @sDeliveryStatus    NVARCHAR(50) = NULL,
    @sExternalMessageId NVARCHAR(200) = NULL,
    @dtDeliveredAt      DATETIME2 = NULL,
    @Limit              INT = NULL,
    @Offset             INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Insert Log
    IF @sAction = 'insert'
    BEGIN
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
    END

    -- 2. Update Delivery Status
    ELSE IF @sAction = 'updateStatus'
    BEGIN
        UPDATE [Adt].[NotificationLogs]
        SET sDeliveryStatus = @sDeliveryStatus,
            dtDeliveredAt = @dtDeliveredAt
        WHERE iNotificationLogId = @iId;
    END

    -- 3. Increment Retry Count
    ELSE IF @sAction = 'incrementRetry'
    BEGIN
        UPDATE [Adt].[NotificationLogs]
        SET iRetryCount = iRetryCount + 1
        WHERE iNotificationLogId = @iId;
    END

    -- 4. Count By User
    ELSE IF @sAction = 'countByUser'
    BEGIN
        SELECT COUNT(*) AS iTotalCount
        FROM [Adt].[NotificationLogs]
        WHERE iUserId = @iUserId;
    END

    -- 5. Get Paged By User
    ELSE IF @sAction = 'getPagedByUser'
    BEGIN
        SELECT 
            iNotificationLogId,
            iUserId,
            sChannel,
            sTemplateName,
            sMessageContent,
            sDeliveryStatus,
            iRetryCount,
            sExternalMessageId,
            dtCreatedAt,
            dtDeliveredAt
        FROM [Adt].[NotificationLogs]
        WHERE iUserId = @iUserId
        ORDER BY iNotificationLogId DESC
        OFFSET ISNULL(@Offset, 0) ROWS
        FETCH NEXT ISNULL(@Limit, 50) ROWS ONLY;
    END
END;
GO
