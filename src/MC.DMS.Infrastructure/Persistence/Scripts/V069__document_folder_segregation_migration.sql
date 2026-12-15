-- ============================================================================
-- V069: Document Folder Segregation — Migration Support (Zone / Block / Date)
-- ============================================================================
-- Provides stored procedures to retrieve active documents and atomically
-- update document storage paths during the Zone/Block/DD__MM__YYYY folder
-- segregation migration.
-- ============================================================================

CREATE OR ALTER PROCEDURE [dms].[sp_update_document_storage_path]
    @iDocId         INT,
    @sNewStorageKey NVARCHAR(1000)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [dms].[Documents]
    SET [sStorageKey]  = @sNewStorageKey,
        [sFilePath]    = @sNewStorageKey,
        [dtUpdatedAt]  = SYSDATETIMEOFFSET()
    WHERE [iDocId] = @iDocId
      AND ([bIsDeleted] = 0 OR [bIsDeleted] IS NULL);
END;
GO

CREATE OR ALTER PROCEDURE [dms].[sp_get_documents_for_folder_migration]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        d.[iDocId],
        d.[sStorageKey],
        d.[sFilePath],
        ISNULL(d.[iZoneId], 0)                      AS [iZoneId],
        d.[iWardId],
        CAST(d.[dtCreatedDate] AS DATETIMEOFFSET)   AS [dtCreatedDate],
        ISNULL(NULLIF(LTRIM(RTRIM(z.[sZoneName])), N''), N'Unzoned') AS [sZoneName],
        COALESCE(
            NULLIF(LTRIM(RTRIM(w.[sWardName])), N''),
            CASE WHEN w.[iWardNumber] IS NOT NULL THEN N'Block_' + CAST(w.[iWardNumber] AS NVARCHAR(20)) END,
            N'Unblocked'
        )                                           AS [sBlockName]
    FROM [dms].[Documents] d WITH (NOLOCK)
    LEFT JOIN [master].[Zone] z WITH (NOLOCK) ON d.[iZoneId] = z.[iZoneId]
    LEFT JOIN [master].[Ward] w WITH (NOLOCK) ON d.[iWardId] = w.[iWardId]
    WHERE (d.[bIsDeleted] = 0 OR d.[bIsDeleted] IS NULL)
      AND d.[dFileSize] > 0
      AND NULLIF(LTRIM(RTRIM(d.[sStorageKey])), N'') IS NOT NULL
    ORDER BY d.[iDocId];
END;
GO

CREATE OR ALTER PROCEDURE [dms].[sp_update_document_version_storage_path]
    @iVersionId     INT,
    @sNewStorageKey NVARCHAR(1000)
AS
BEGIN
    SET NOCOUNT ON;

    IF OBJECT_ID(N'[dms].[DocumentVersions]', N'U') IS NOT NULL
    BEGIN
        UPDATE [dms].[DocumentVersions]
        SET [sStorageKey] = @sNewStorageKey
        WHERE [iVersionId] = @iVersionId;
    END
END;
GO
