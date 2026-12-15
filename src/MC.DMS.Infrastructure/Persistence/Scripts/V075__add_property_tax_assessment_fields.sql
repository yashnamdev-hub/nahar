-- ============================================================================
-- V075: Add Assessment-Related Metadata Fields to Property Tax Assessment Files
-- ============================================================================
-- Target Category: iCategoryId = 1 ("Property Tax Assessment Files")
-- Preserves all 11 existing fields and their bIsRequired flags unchanged.
-- Adds the remaining assessment-related fields (all optional / bIsRequired = 0),
-- including separate optional fields for PropertyTypeOther, BankPledgedRemarks,
-- and DisputeRemarks.
-- ============================================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

DECLARE @TargetCategoryId INT = 1; -- Property Tax Assessment Files

-- Verify target category exists
IF NOT EXISTS (SELECT 1 FROM [master].[Category] WHERE [iCategoryId] = @TargetCategoryId AND [bIsActive] = 1)
BEGIN
    RAISERROR('Target Category ID 1 (Property Tax Assessment Files) not found or inactive.', 16, 1);
    ROLLBACK TRANSACTION;
    RETURN;
END

DECLARE @NewFields TABLE
(
    [Seq]              INT            NOT NULL,
    [sFieldName]       NVARCHAR(100)  NOT NULL,
    [sFieldLabel]      NVARCHAR(200)  NOT NULL,
    [sDataType]        NVARCHAR(30)   NOT NULL,
    [sPlaceholder]     NVARCHAR(200)  NULL,
    [sValidationRegex] NVARCHAR(200)  NULL,
    [iMaxLength]       INT            NULL,
    [bIsRequired]      BIT            NOT NULL
);

INSERT INTO @NewFields
    ([Seq], [sFieldName], [sFieldLabel], [sDataType], [sPlaceholder], [sValidationRegex], [iMaxLength], [bIsRequired])
VALUES
    (1,  N'PropertyNumberInsideFile', N'Property Number (As Per Inside File)', N'text',     N'Enter property number as per inside file',                  NULL,           50,  0),
    (2,  N'MobileNumberOfOwner',      N'Mobile Number Of Owner',               N'text',     N'Enter 10-digit mobile number',                             N'^[0-9]{10}$', 15,  0),
    (3,  N'MclPropertyNoNew',         N'MCL Property No (New)',                N'text',     N'Enter new MCL property number',                            NULL,           50,  0),
    (4,  N'MclPropertyNoOld',         N'MCL Property No (Old)',                N'text',     N'Enter old MCL property number',                            NULL,           50,  0),
    (5,  N'TokenNumber',              N'Token Number',                         N'text',     N'Enter token number',                                       NULL,           50,  0),
    (6,  N'PropertyType',             N'Property Type',                        N'text',     N'Commercial / Residential / Industrial / School / Other',   NULL,           50,  0),
    (7,  N'PropertyTypeOther',        N'Property Type (If Other, Specify)',    N'text',     N'Specify other property type',                              NULL,           100, 0),
    (8,  N'FloorWiseDetails',         N'Floor-wise Details',                   N'textarea', N'Enter number of floors and floor-wise details',            NULL,           500, 0),
    (9,  N'AreaSqYards',              N'Area (in Sq. Yards)',                  N'decimal',  N'Enter area in Sq. Yards',                                  NULL,           20,  0),
    (10, N'CoveredArea',              N'Covered Area',                         N'decimal',  N'Enter covered area',                                       NULL,           20,  0),
    (11, N'TypeOfOwnership',          N'Type of Ownership',                    N'text',     N'Owned / Tenant / Co-owned',                                NULL,           50,  0),
    (12, N'BankPledged',              N'Bank Pledged (Yes / No)',              N'text',     N'Yes or No',                                                NULL,           10,  0),
    (13, N'BankPledgedRemarks',       N'Bank Pledged Remarks',                 N'textarea', N'If Yes, enter bank pledged remarks',                       NULL,           300, 0),
    (14, N'Dispute',                  N'Disputed (Yes / No)',                  N'text',     N'Yes or No',                                                NULL,           10,  0),
    (15, N'DisputeRemarks',           N'Dispute Remarks',                      N'textarea', N'If Yes, enter dispute remarks',                            NULL,           300, 0);

-- 1. Insert any missing field definitions into [master].[DocumentMetadataField]
INSERT INTO [master].[DocumentMetadataField]
    ([sFieldName], [sFieldLabel], [sDataType], [sPlaceholder], [sValidationRegex], [iMaxLength], [bIsActive])
SELECT
    nf.[sFieldName],
    nf.[sFieldLabel],
    nf.[sDataType],
    nf.[sPlaceholder],
    nf.[sValidationRegex],
    nf.[iMaxLength],
    1
FROM @NewFields nf
WHERE NOT EXISTS
(
    SELECT 1
    FROM [master].[DocumentMetadataField] f
    WHERE f.[sFieldName] = nf.[sFieldName]
);

-- Ensure any existing matching fields are active
UPDATE f
SET f.[bIsActive]     = 1,
    f.[dtUpdatedDate] = SYSDATETIME()
FROM [master].[DocumentMetadataField] f
JOIN @NewFields nf
  ON f.[sFieldName] = nf.[sFieldName]
WHERE f.[bIsActive] = 0;

-- 2. Determine starting display order after existing active fields in Category 1
DECLARE @BaseOrder INT = ISNULL(
    (
        SELECT MAX([iDisplayOrder])
        FROM [master].[DocumentCategoryMetadata]
        WHERE [iCategoryId] = @TargetCategoryId
          AND [bIsActive] = 1
    ),
    0
);

-- 3a. Reactivate any previously inactive mappings for these fields on Category 1
UPDATE cm
SET cm.[bIsActive]     = 1,
    cm.[bIsRequired]   = nf.[bIsRequired],
    cm.[iDisplayOrder] = @BaseOrder + nf.[Seq],
    cm.[dtUpdatedDate] = SYSDATETIME()
FROM [master].[DocumentCategoryMetadata] cm
JOIN [master].[DocumentMetadataField] f
  ON cm.[iMetadataFieldId] = f.[iMetadataFieldId]
JOIN @NewFields nf
  ON f.[sFieldName] = nf.[sFieldName]
WHERE cm.[iCategoryId] = @TargetCategoryId
  AND cm.[bIsActive] = 0;

-- 3b. Insert new category-metadata mappings for Category 1
INSERT INTO [master].[DocumentCategoryMetadata]
    ([iCategoryId], [iMetadataFieldId], [bIsRequired], [iDisplayOrder], [bIsActive])
SELECT
    @TargetCategoryId,
    f.[iMetadataFieldId],
    nf.[bIsRequired],
    @BaseOrder + nf.[Seq],
    1
FROM @NewFields nf
JOIN [master].[DocumentMetadataField] f
  ON f.[sFieldName] = nf.[sFieldName]
WHERE NOT EXISTS
(
    SELECT 1
    FROM [master].[DocumentCategoryMetadata] cm
    WHERE cm.[iCategoryId] = @TargetCategoryId
      AND cm.[iMetadataFieldId] = f.[iMetadataFieldId]
);

COMMIT TRANSACTION;

-- 4. Verification query: inspect all active fields for Property Tax Assessment Files
SELECT
    c.[iCategoryId],
    c.[sCategoryName],
    cm.[iDisplayOrder],
    f.[iMetadataFieldId],
    f.[sFieldName],
    f.[sFieldLabel],
    f.[sDataType],
    f.[iMaxLength],
    f.[sValidationRegex],
    cm.[bIsRequired],
    cm.[bIsActive]
FROM [master].[Category] c
JOIN [master].[DocumentCategoryMetadata] cm
  ON c.[iCategoryId] = cm.[iCategoryId]
JOIN [master].[DocumentMetadataField] f
  ON cm.[iMetadataFieldId] = f.[iMetadataFieldId]
WHERE c.[iCategoryId] = @TargetCategoryId
ORDER BY cm.[iDisplayOrder];
GO
