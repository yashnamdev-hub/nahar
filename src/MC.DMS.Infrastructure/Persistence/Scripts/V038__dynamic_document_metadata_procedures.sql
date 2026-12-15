USE [mc_ludhiyana_db]
GO

SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

-- ============================================================================
-- 1. Stored Procedure: [dms].[sp_DocumentMetadata_GetDefinition]
-- Returns the dynamic metadata fields mapped to a document's category,
-- including any saved values from [dms].[DocumentMetadata].
-- ============================================================================
IF OBJECT_ID('[dms].[sp_DocumentMetadata_GetDefinition]', 'P') IS NOT NULL
    DROP PROCEDURE [dms].[sp_DocumentMetadata_GetDefinition]
GO

CREATE PROCEDURE [dms].[sp_DocumentMetadata_GetDefinition]
(
    @iDocId INT = NULL,
    @iCategoryId INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- If categoryId is not explicitly passed, resolve it from the document record
    IF (@iCategoryId IS NULL AND @iDocId IS NOT NULL)
    BEGIN
        SELECT @iCategoryId = [iCategoryId]
        FROM [dms].[Documents]
        WHERE [iDocId] = @iDocId;
    END

    -- Return dynamic category metadata field definitions and current values
    SELECT
        f.[iMetadataFieldId],
        f.[sFieldName],
        f.[sFieldLabel],
        f.[sDataType],
        f.[sPlaceholder],
        f.[sValidationRegex],
        f.[iMaxLength],
        cm.[bIsRequired],
        cm.[iDisplayOrder],
        dm.[sFieldValue]
    FROM [master].[DocumentCategoryMetadata] cm
    INNER JOIN [master].[DocumentMetadataField] f 
        ON cm.[iMetadataFieldId] = f.[iMetadataFieldId]
    LEFT JOIN [dms].[DocumentMetadata] dm 
        ON dm.[iDocId] = @iDocId 
       AND dm.[iMetadataFieldId] = f.[iMetadataFieldId]
    WHERE cm.[iCategoryId] = @iCategoryId
      AND cm.[bIsActive] = 1
      AND f.[bIsActive] = 1
    ORDER BY cm.[iDisplayOrder] ASC, f.[sFieldLabel] ASC;
END
GO

-- ============================================================================
-- 2. Stored Procedure: [dms].[sp_DocumentMetadata_Save]
-- Upserts dynamic key-value metadata pairs for a document from a JSON array.
-- ============================================================================
IF OBJECT_ID('[dms].[sp_DocumentMetadata_Save]', 'P') IS NOT NULL
    DROP PROCEDURE [dms].[sp_DocumentMetadata_Save]
GO

CREATE PROCEDURE [dms].[sp_DocumentMetadata_Save]
(
    @iDocId INT,
    @iUserId INT,
    @jsonValues NVARCHAR(MAX)
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Merge dynamic values from JSON payload
        MERGE INTO [dms].[DocumentMetadata] AS target
        USING
        (
            SELECT
                @iDocId AS iDocId,
                JSON_VALUE(value, '$.FieldId') AS iMetadataFieldId,
                JSON_VALUE(value, '$.Value') AS sFieldValue
            FROM OPENJSON(@jsonValues)
            WHERE JSON_VALUE(value, '$.FieldId') IS NOT NULL
        ) AS source
        ON target.[iDocId] = source.iDocId 
       AND target.[iMetadataFieldId] = source.iMetadataFieldId
        WHEN MATCHED THEN
            UPDATE SET
                target.[sFieldValue] = source.sFieldValue,
                target.[dtUpdatedDate] = SYSDATETIME(),
                target.[iUpdatedBy] = @iUserId
        WHEN NOT MATCHED THEN
            INSERT
            (
                [iDocId],
                [iMetadataFieldId],
                [sFieldValue],
                [dtCreatedDate],
                [dtUpdatedDate],
                [iUpdatedBy]
            )
            VALUES
            (
                source.iDocId,
                source.iMetadataFieldId,
                source.sFieldValue,
                SYSDATETIME(),
                SYSDATETIME(),
                @iUserId
            );

        -- Sync iZoneId and iWardId to dms.Documents if provided in metadata
        DECLARE @parsedZoneName NVARCHAR(200), @parsedWardName NVARCHAR(200);
        
        SELECT @parsedZoneName = sFieldValue 
        FROM [dms].[DocumentMetadata] dm
        JOIN [master].[DocumentMetadataField] mf ON dm.iMetadataFieldId = mf.iMetadataFieldId
        WHERE dm.iDocId = @iDocId AND mf.sFieldName = 'Zone';

        SELECT @parsedWardName = sFieldValue 
        FROM [dms].[DocumentMetadata] dm
        JOIN [master].[DocumentMetadataField] mf ON dm.iMetadataFieldId = mf.iMetadataFieldId
        WHERE dm.iDocId = @iDocId AND mf.sFieldName IN ('WardNumber', 'Ward');

        DECLARE @syncZoneId INT = NULL, @syncWardId INT = NULL;
        IF @parsedZoneName IS NOT NULL
        BEGIN
            SELECT TOP 1 @syncZoneId = iZoneId 
            FROM [master].[Zone] 
            WHERE sZoneName = @parsedZoneName 
               OR sZoneName LIKE '%' + @parsedZoneName
               OR CAST(iZoneId AS NVARCHAR(50)) = @parsedZoneName;
        END

        IF @parsedWardName IS NOT NULL
        BEGIN
            SELECT TOP 1 @syncWardId = iWardId 
            FROM [master].[Ward] 
            WHERE sWardName = @parsedWardName 
               OR sWardName LIKE '%' + @parsedWardName
               OR CAST(iWardId AS NVARCHAR(50)) = @parsedWardName
               OR CAST(iWardNumber AS NVARCHAR(50)) = @parsedWardName;
        END

        -- Update document updated timestamp and zone/ward if resolved
        UPDATE [dms].[Documents]
        SET 
            [iZoneId] = COALESCE(@syncZoneId, [iZoneId]),
            [iWardId] = COALESCE(@syncWardId, [iWardId]),
            [dtUpdatedAt] = SYSDATETIME()
        WHERE [iDocId] = @iDocId;

        COMMIT TRANSACTION;

        SELECT 200 AS StatusCode, 'Metadata saved successfully.' AS Message;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

-- ============================================================================
-- 3. Stored Procedure: [dms].[sp_Maker_SubmitToQulitychecker]
-- Atomically transitions document status from 'Pending Metadata' to 'Pending Agency Check'.
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_Maker_SubmitToQulitychecker]
(
    @iDocId INT,
    @iUserId INT,
    @sRemarks NVARCHAR(MAX) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF NOT EXISTS (SELECT 1 FROM [dms].[Documents] WHERE [iDocId] = @iDocId AND [bIsDeleted] = 0)
        BEGIN
            RAISERROR('Document not found or has been deleted.', 16, 1);
            RETURN;
        END

        -- Transition digitization status and status ID to Pending Agency Check
        UPDATE [dms].[Documents]
        SET
            [sDigitizationStatus] = 'Pending Agency Check',
            [iStatusId] = 20,
            [dtQcSubmittedAt] = SYSDATETIMEOFFSET(),
            [dtUpdatedAt] = SYSDATETIME()
        WHERE [iDocId] = @iDocId;

        COMMIT TRANSACTION;
        SELECT 200 AS StatusCode, 'Document submitted to Agency Checker QC.' AS Message;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- Synonym / Compatibility wrapper for sp_Maker_SubmitToQc
CREATE OR ALTER PROCEDURE [dms].[sp_Maker_SubmitToQc]
(
    @iDocId INT,
    @iUserId INT,
    @sRemarks NVARCHAR(MAX) = NULL
)
AS
BEGIN
    EXEC [dms].[sp_Maker_SubmitToQulitychecker] @iDocId = @iDocId, @iUserId = @iUserId, @sRemarks = @sRemarks;
END;
GO

-- ============================================================================
-- 4. Stored Procedure: [dms].[sp_AgencyChecker_GetPendingDocs]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_AgencyChecker_GetPendingDocs]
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
            WHEN d.dtQcSlaDeadline IS NOT NULL AND SYSDATETIMEOFFSET() > d.dtQcSlaDeadline 
            THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS bIsSlaBreached,
        COUNT(*) OVER() AS TotalCount
    FROM [dms].[Documents] d
    LEFT JOIN [dms].[DigitizationBatches] b ON d.iBatchId = b.iBatchId
    LEFT JOIN [master].[Department] dept ON d.iDepartmentId = dept.iDepartmentId
    LEFT JOIN [master].[User] u ON d.iUploadedBy = u.iUserId
    LEFT JOIN [master].[Status] st ON d.iStatusId = st.iStatusId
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
END;
GO

-- ============================================================================
-- 5. Stored Procedure: [dms].[sp_AgencyChecker_ClaimDocument]
-- Fixes table name to [dms].[DigitizationStatusHistory]
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_AgencyChecker_ClaimDocument]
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

-- ============================================================================
-- 6. Stored Procedure: [dms].[sp_AgencyChecker_GetDashboardCounts]
-- Accurate metrics matching active available queue and active review bucket
-- ============================================================================
CREATE OR ALTER PROCEDURE [dms].[sp_AgencyChecker_GetDashboardCounts]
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
            LEFT JOIN [master].[Status] s
                ON d.iStatusId = s.iStatusId
            WHERE (s.sStatus = 'Pending Agency Check' OR d.sDigitizationStatus = 'Pending Agency Check' OR d.iStatusId = 20)
              AND d.dtQcSlaDeadline IS NOT NULL
              AND SYSDATETIMEOFFSET() > d.dtQcSlaDeadline
              AND d.bIsActive = 1
              AND (d.bIsDeleted = 0 OR d.bIsDeleted IS NULL)
        ) AS SlaBreachedCount

    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
END;
GO


