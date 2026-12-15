-- ============================================================================
-- V070: Add Father's Name Metadata Field to All Property Tax Categories
-- ============================================================================
-- In MunicipalCorporationLudhianaDB:
--   - Department 1 ("Property Tax") has 10 categories (iCategoryId 1..10).
--   - Categories 1, 3, 9, 10 already map iMetadataFieldId = 3
--     ('FatherHusbandName' / 'Father/Husband Name') at iDisplayOrder = 3.
--   - Categories 2, 4, 5, 6, 7, 8 are missing Father's Name.
--   - Field 'FatherName' ('Father Name', iMetadataFieldId = 62) also exists
--     in [master].[DocumentMetadataField] (used by Birth/Death categories).
--
-- Default below maps 'FatherHusbandName' so all 10 Property Tax categories
-- remain consistent without duplicating Father/Husband Name & Father Name on
-- categories 1, 3, 9, 10.
-- To map 'FatherName' ('Father Name') instead, change @TargetFieldName below
-- to N'FatherName' (and optionally adjust the duplicate guard).
-- ============================================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

DECLARE @TargetFieldName NVARCHAR(100) = N'FatherHusbandName'; -- or N'FatherName'
DECLARE @FieldId         INT;

-- 1. Resolve or create the metadata field definition
SELECT @FieldId = [iMetadataFieldId]
FROM [master].[DocumentMetadataField]
WHERE [sFieldName] = @TargetFieldName;

IF @FieldId IS NULL
BEGIN
    INSERT INTO [master].[DocumentMetadataField]
        ([sFieldName], [sFieldLabel], [sDataType], [sPlaceholder], [sValidationRegex], [iMaxLength], [bIsActive])
    VALUES
        (
            @TargetFieldName,
            CASE WHEN @TargetFieldName = N'FatherName' THEN N'Father Name' ELSE N'Father/Husband Name' END,
            N'text',
            CASE WHEN @TargetFieldName = N'FatherName' THEN N'Enter father name' ELSE N'Enter father/husband name' END,
            NULL,
            100,
            1
        );

    SET @FieldId = SCOPE_IDENTITY();
END
ELSE
BEGIN
    -- Ensure the field is active
    UPDATE [master].[DocumentMetadataField]
    SET [bIsActive]     = 1,
        [dtUpdatedDate] = SYSDATETIME()
    WHERE [iMetadataFieldId] = @FieldId
      AND [bIsActive] = 0;
END

-- 2. Identify active Property Tax categories (Department 1) missing a Father field
DECLARE @TargetCategories TABLE
(
    [iCategoryId]  INT NOT NULL PRIMARY KEY,
    [InsertOrder]  INT NOT NULL
);

INSERT INTO @TargetCategories ([iCategoryId], [InsertOrder])
SELECT
    c.[iCategoryId],
    -- Place right after OwnerName (if present), else after the first field (PropertyId)
    ISNULL(
        (
            SELECT MAX(cmOwner.[iDisplayOrder]) + 1
            FROM [master].[DocumentCategoryMetadata] cmOwner
            JOIN [master].[DocumentMetadataField] fOwner
              ON cmOwner.[iMetadataFieldId] = fOwner.[iMetadataFieldId]
            WHERE cmOwner.[iCategoryId] = c.[iCategoryId]
              AND cmOwner.[bIsActive] = 1
              AND fOwner.[sFieldName] = N'OwnerName'
        ),
        2
    ) AS [InsertOrder]
FROM [master].[Category] c
WHERE c.[iDepartmentId] = 1
  AND c.[bIsActive] = 1
  -- Skip categories that already have ANY active FatherName / FatherHusbandName field
  AND NOT EXISTS
  (
      SELECT 1
      FROM [master].[DocumentCategoryMetadata] cmExisting
      JOIN [master].[DocumentMetadataField] fExisting
        ON cmExisting.[iMetadataFieldId] = fExisting.[iMetadataFieldId]
      WHERE cmExisting.[iCategoryId] = c.[iCategoryId]
        AND cmExisting.[bIsActive] = 1
        AND fExisting.[sFieldName] IN (N'FatherHusbandName', N'FatherName')
  );

-- 3. Shift existing display orders at or after InsertOrder so Father's Name sits cleanly in order
UPDATE cm
SET cm.[iDisplayOrder] = cm.[iDisplayOrder] + 1,
    cm.[dtUpdatedDate] = SYSDATETIME()
FROM [master].[DocumentCategoryMetadata] cm
JOIN @TargetCategories tc
  ON cm.[iCategoryId] = tc.[iCategoryId]
WHERE cm.[iDisplayOrder] >= tc.[InsertOrder]
  AND cm.[iMetadataFieldId] <> @FieldId;

-- 4a. Reactivate if the (iCategoryId, @FieldId) mapping previously existed as inactive
UPDATE cm
SET cm.[bIsActive]     = 1,
    cm.[bIsRequired]   = 0, -- set to 1 if Father's Name must be mandatory
    cm.[iDisplayOrder] = tc.[InsertOrder],
    cm.[dtUpdatedDate] = SYSDATETIME()
FROM [master].[DocumentCategoryMetadata] cm
JOIN @TargetCategories tc
  ON cm.[iCategoryId] = tc.[iCategoryId]
WHERE cm.[iMetadataFieldId] = @FieldId;

-- 4b. Insert new category-metadata mappings
INSERT INTO [master].[DocumentCategoryMetadata]
    ([iCategoryId], [iMetadataFieldId], [bIsRequired], [iDisplayOrder], [bIsActive])
SELECT
    tc.[iCategoryId],
    @FieldId,
    0, -- optional (matches categories 1, 3, 9, 10; change to 1 to make required)
    tc.[InsertOrder],
    1
FROM @TargetCategories tc
WHERE NOT EXISTS
(
    SELECT 1
    FROM [master].[DocumentCategoryMetadata] cm
    WHERE cm.[iCategoryId] = tc.[iCategoryId]
      AND cm.[iMetadataFieldId] = @FieldId
);

COMMIT TRANSACTION;

-- 5. Verification query: inspect all Property Tax categories and their active fields
SELECT
    c.[iCategoryId],
    c.[sCategoryName],
    cm.[iDisplayOrder],
    f.[iMetadataFieldId],
    f.[sFieldName],
    f.[sFieldLabel],
    cm.[bIsRequired],
    cm.[bIsActive]
FROM [master].[Category] c
JOIN [master].[DocumentCategoryMetadata] cm
  ON c.[iCategoryId] = cm.[iCategoryId]
JOIN [master].[DocumentMetadataField] f
  ON cm.[iMetadataFieldId] = f.[iMetadataFieldId]
WHERE c.[iDepartmentId] = 1
ORDER BY c.[iCategoryId], cm.[iDisplayOrder];
GO
