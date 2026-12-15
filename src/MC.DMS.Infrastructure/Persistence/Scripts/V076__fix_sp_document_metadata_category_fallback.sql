-- ============================================================================
-- V076: Fallback in sp_DocumentMetadata ('Get') when Document.iCategoryId is NULL
-- ============================================================================
-- Ensures Checker and Maker still see saved [dms].[DocumentMetadata] rows even
-- if [dms].[Documents].[iCategoryId] was not yet populated on the document.
-- ============================================================================

CREATE OR ALTER PROCEDURE [dms].[sp_DocumentMetadata]
(
    @Action        NVARCHAR(50),
    @iDocId        INT = NULL,
    @iCategoryId   INT = NULL,
    @iUserId       INT = NULL,
    @jsonValues    NVARCHAR(MAX) = NULL,
    @sRemarks      NVARCHAR(MAX) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- ACTION: 'Get'
    IF @Action = 'Get'
    BEGIN
        IF (@iCategoryId IS NULL AND @iDocId IS NOT NULL)
        BEGIN
            SELECT @iCategoryId = [iCategoryId]
            FROM [dms].[Documents]
            WHERE [iDocId] = @iDocId;
        END

        IF (@iCategoryId IS NOT NULL)
        BEGIN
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
        ELSE IF (@iDocId IS NOT NULL)
        BEGIN
            -- Fallback: return saved metadata values if Document.iCategoryId is NULL
            SELECT
                f.[iMetadataFieldId],
                f.[sFieldName],
                f.[sFieldLabel],
                f.[sDataType],
                f.[sPlaceholder],
                f.[sValidationRegex],
                f.[iMaxLength],
                CAST(0 AS BIT) AS [bIsRequired],
                CAST(ROW_NUMBER() OVER (ORDER BY f.[iMetadataFieldId]) AS INT) AS [iDisplayOrder],
                dm.[sFieldValue]
            FROM [dms].[DocumentMetadata] dm
            INNER JOIN [master].[DocumentMetadataField] f
                ON dm.[iMetadataFieldId] = f.[iMetadataFieldId]
            WHERE dm.[iDocId] = @iDocId
              AND f.[bIsActive] = 1
            ORDER BY f.[iMetadataFieldId] ASC;
        END

        RETURN;
    END

    -- ACTION: 'Save'
    IF @Action = 'Save'
    BEGIN
        SET XACT_ABORT ON;
        BEGIN TRY
            BEGIN TRANSACTION;

            IF @jsonValues IS NOT NULL AND ISJSON(@jsonValues) = 1
            BEGIN
                MERGE INTO [dms].[DocumentMetadata] AS target
                USING
                (
                    SELECT
                        @iDocId AS iDocId,
                        CAST(JSON_VALUE(value, '$.FieldId') AS INT) AS iMetadataFieldId,
                        JSON_VALUE(value, '$.Value') AS sFieldValue
                    FROM OPENJSON(@jsonValues)
                    WHERE JSON_VALUE(value, '$.FieldId') IS NOT NULL
                ) AS source
                ON target.[iDocId] = source.iDocId 
               AND target.[iMetadataFieldId] = source.iMetadataFieldId
                WHEN MATCHED THEN
                    UPDATE SET
                        target.[sFieldValue] = source.sFieldValue,
                        target.[dtUpdatedDate] = SYSDATETIMEOFFSET(),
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
                        SYSDATETIMEOFFSET(),
                        SYSDATETIMEOFFSET(),
                        @iUserId
                    );
            END

            -- Sync Zone and Ward/Block back to [dms].[Documents]
            DECLARE @parsedZone NVARCHAR(200), @parsedWard NVARCHAR(200);
            
            SELECT @parsedZone = sFieldValue 
            FROM [dms].[DocumentMetadata] dm
            JOIN [master].[DocumentMetadataField] mf ON dm.iMetadataFieldId = mf.iMetadataFieldId
            WHERE dm.iDocId = @iDocId AND mf.sFieldName = 'Zone';

            SELECT @parsedWard = sFieldValue 
            FROM [dms].[DocumentMetadata] dm
            JOIN [master].[DocumentMetadataField] mf ON dm.iMetadataFieldId = mf.iMetadataFieldId
            WHERE dm.iDocId = @iDocId AND mf.sFieldName IN ('WardNumber', 'Ward', 'BlockNumber', 'Block');

            DECLARE @syncZoneId INT = NULL, @syncWardId INT = NULL;
            IF @parsedZone IS NOT NULL
            BEGIN
                SELECT TOP 1 @syncZoneId = iZoneId 
                FROM [master].[Zone] 
                WHERE sZoneName = @parsedZone 
                   OR sZoneName LIKE '%' + @parsedZone
                   OR CAST(iZoneId AS NVARCHAR(50)) = @parsedZone;
            END

            IF @parsedWard IS NOT NULL
            BEGIN
                SELECT TOP 1 @syncWardId = iWardId 
                FROM [master].[Ward] 
                WHERE sWardName = @parsedWard 
                   OR REPLACE(sWardName, N'Ward', N'Block') = @parsedWard
                   OR sWardName LIKE '%' + @parsedWard
                   OR CAST(iWardId AS NVARCHAR(50)) = @parsedWard
                   OR CAST(iWardNumber AS NVARCHAR(50)) = @parsedWard;
            END

            UPDATE [dms].[Documents]
            SET 
                [iZoneId] = COALESCE(@syncZoneId, [iZoneId]),
                [iWardId] = COALESCE(@syncWardId, [iWardId]),
                [dtUpdatedAt] = SYSDATETIMEOFFSET()
            WHERE [iDocId] = @iDocId;

            COMMIT TRANSACTION;
            SELECT 200 AS StatusCode, 'Metadata saved successfully.' AS Message;
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH

        RETURN;
    END

    -- ACTION: 'MakerSubmitToQc'
    IF @Action = 'MakerSubmitToQc'
    BEGIN
        SET XACT_ABORT ON;
        BEGIN TRY
            BEGIN TRANSACTION;

            IF NOT EXISTS (SELECT 1 FROM [dms].[Documents] WHERE [iDocId] = @iDocId AND [bIsDeleted] = 0)
            BEGIN
                RAISERROR('Document not found or has been deleted.', 16, 1);
                RETURN;
            END

            UPDATE [dms].[Documents]
            SET
                [sDigitizationStatus] = N'Pending Agency Check',
                [iStatusId] = 20,
                [dtQcSubmittedAt] = SYSDATETIMEOFFSET(),
                [dtUpdatedAt] = SYSDATETIMEOFFSET()
            WHERE [iDocId] = @iDocId;

            COMMIT TRANSACTION;
            SELECT 200 AS StatusCode, 'Document submitted to Agency Checker QC.' AS Message;
        END TRY
        BEGIN CATCH
            IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
            THROW;
        END CATCH

        RETURN;
    END

    SELECT 400 AS StatusCode, 'Invalid Action specified.' AS Message;
END;
GO
