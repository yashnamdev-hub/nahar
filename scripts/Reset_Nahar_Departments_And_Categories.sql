-- ============================================================================
-- Nahar-DMS: Reset & Seed Real Estate Main Categories ([master].[Department])
--            and Sub-Categories ([master].[Category])
-- Source: DMS Scope Checklist (10 Main Categories, 29 Sub-Categories)
-- ============================================================================

USE [Nahar-DMS];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    -- ------------------------------------------------------------------------
    -- 1. Capture and temporarily drop any Foreign Keys referencing
    --    [master].[Category] or [master].[Department] so TRUNCATE TABLE works
    -- ------------------------------------------------------------------------
    DECLARE @FKs TABLE (
        [RowId]         INT IDENTITY(1,1) PRIMARY KEY,
        [ParentTable]   NVARCHAR(512) NOT NULL,
        [FkName]        SYSNAME NOT NULL,
        [DropSql]       NVARCHAR(MAX) NOT NULL,
        [AddCheckSql]   NVARCHAR(MAX) NOT NULL,
        [AddNoCheckSql] NVARCHAR(MAX) NOT NULL
    );

    INSERT INTO @FKs ([ParentTable], [FkName], [DropSql], [AddCheckSql], [AddNoCheckSql])
    SELECT
        QUOTENAME(ps.[name]) + N'.' + QUOTENAME(pt.[name]),
        fk.[name],
        N'ALTER TABLE ' + QUOTENAME(ps.[name]) + N'.' + QUOTENAME(pt.[name])
            + N' DROP CONSTRAINT ' + QUOTENAME(fk.[name]) + N';',
        N'ALTER TABLE ' + QUOTENAME(ps.[name]) + N'.' + QUOTENAME(pt.[name])
            + N' WITH CHECK ADD CONSTRAINT ' + QUOTENAME(fk.[name])
            + N' FOREIGN KEY (' + parentCols.[ColList] + N') REFERENCES '
            + QUOTENAME(rs.[name]) + N'.' + QUOTENAME(rt.[name])
            + N' (' + refCols.[ColList] + N')'
            + CASE fk.[delete_referential_action]
                WHEN 1 THEN N' ON DELETE CASCADE'
                WHEN 2 THEN N' ON DELETE SET NULL'
                WHEN 3 THEN N' ON DELETE SET DEFAULT'
                ELSE N'' END
            + CASE fk.[update_referential_action]
                WHEN 1 THEN N' ON UPDATE CASCADE'
                WHEN 2 THEN N' ON UPDATE SET NULL'
                WHEN 3 THEN N' ON UPDATE SET DEFAULT'
                ELSE N'' END
            + N';',
        N'ALTER TABLE ' + QUOTENAME(ps.[name]) + N'.' + QUOTENAME(pt.[name])
            + N' WITH NOCHECK ADD CONSTRAINT ' + QUOTENAME(fk.[name])
            + N' FOREIGN KEY (' + parentCols.[ColList] + N') REFERENCES '
            + QUOTENAME(rs.[name]) + N'.' + QUOTENAME(rt.[name])
            + N' (' + refCols.[ColList] + N')'
            + CASE fk.[delete_referential_action]
                WHEN 1 THEN N' ON DELETE CASCADE'
                WHEN 2 THEN N' ON DELETE SET NULL'
                WHEN 3 THEN N' ON DELETE SET DEFAULT'
                ELSE N'' END
            + CASE fk.[update_referential_action]
                WHEN 1 THEN N' ON UPDATE CASCADE'
                WHEN 2 THEN N' ON UPDATE SET NULL'
                WHEN 3 THEN N' ON UPDATE SET DEFAULT'
                ELSE N'' END
            + N';'
    FROM sys.foreign_keys fk
    INNER JOIN sys.tables pt ON fk.[parent_object_id] = pt.[object_id]
    INNER JOIN sys.schemas ps ON pt.[schema_id] = ps.[schema_id]
    INNER JOIN sys.tables rt ON fk.[referenced_object_id] = rt.[object_id]
    INNER JOIN sys.schemas rs ON rt.[schema_id] = rs.[schema_id]
    CROSS APPLY (
        SELECT STRING_AGG(QUOTENAME(pc.[name]), N', ') WITHIN GROUP (ORDER BY fkc.[constraint_column_id]) AS [ColList]
        FROM sys.foreign_key_columns fkc
        INNER JOIN sys.columns pc ON fkc.[parent_object_id] = pc.[object_id] AND fkc.[parent_column_id] = pc.[column_id]
        WHERE fkc.[constraint_object_id] = fk.[object_id]
    ) parentCols
    CROSS APPLY (
        SELECT STRING_AGG(QUOTENAME(rc.[name]), N', ') WITHIN GROUP (ORDER BY fkc.[constraint_column_id]) AS [ColList]
        FROM sys.foreign_key_columns fkc
        INNER JOIN sys.columns rc ON fkc.[referenced_object_id] = rc.[object_id] AND fkc.[referenced_column_id] = rc.[column_id]
        WHERE fkc.[constraint_object_id] = fk.[object_id]
    ) refCols
    WHERE fk.[referenced_object_id] IN (
        OBJECT_ID(N'[master].[Category]'),
        OBJECT_ID(N'[master].[Department]')
    );

    DECLARE @i INT = 1, @max INT = (SELECT COUNT(*) FROM @FKs), @sql NVARCHAR(MAX);
    WHILE @i <= @max
    BEGIN
        SELECT @sql = [DropSql] FROM @FKs WHERE [RowId] = @i;
        EXEC sp_executesql @sql;
        SET @i += 1;
    END

    -- ------------------------------------------------------------------------
    -- 2. Truncate existing Categories and Departments (resets IDENTITY to 1)
    -- ------------------------------------------------------------------------
    TRUNCATE TABLE [master].[Category];
    TRUNCATE TABLE [master].[Department];

    -- ------------------------------------------------------------------------
    -- 3. Resolve Zone, User, and column lengths safely
    -- ------------------------------------------------------------------------
    DECLARE @ZoneId INT = NULL;
    IF OBJECT_ID(N'[master].[Zone]', N'U') IS NOT NULL
        SELECT TOP (1) @ZoneId = [iZoneId] FROM [master].[Zone] ORDER BY [iZoneId];

    IF @ZoneId IS NULL
    BEGIN
        DECLARE @IsZoneNullable BIT = (
            SELECT [is_nullable] FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[master].[Department]') AND [name] = N'iZoneId'
        );
        IF @IsZoneNullable = 0 SET @ZoneId = 1;
    END

    DECLARE @UserId INT = NULL;
    IF OBJECT_ID(N'[master].[User]', N'U') IS NOT NULL
        SELECT TOP (1) @UserId = [iUserId] FROM [master].[User] ORDER BY [iUserId];

    IF @UserId IS NULL
    BEGIN
        DECLARE @IsCreatedByNullable BIT = (
            SELECT [is_nullable] FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[master].[Department]') AND [name] = N'iCreatedBy'
        );
        IF @IsCreatedByNullable = 0 SET @UserId = 1;
    END

    -- Check max character length of [sDescription] on [master].[Category]
    DECLARE @MaxDescLen INT = (
        SELECT CASE
            WHEN c.[max_length] = -1 THEN 4000
            WHEN t.[name] IN (N'nvarchar', N'nchar') THEN c.[max_length] / 2
            ELSE c.[max_length]
        END
        FROM sys.columns c
        INNER JOIN sys.types t ON c.[user_type_id] = t.[user_type_id]
        WHERE c.[object_id] = OBJECT_ID(N'[master].[Category]')
          AND c.[name] = N'sDescription'
    );
    SET @MaxDescLen = COALESCE(@MaxDescLen, 500);

    DECLARE @Now DATETIME2(7) = SYSDATETIME();

    -- ------------------------------------------------------------------------
    -- 4. Insert Main Categories into [master].[Department] (CAT-01 .. CAT-10)
    -- ------------------------------------------------------------------------
    INSERT INTO [master].[Department]
    (
        [iZoneId],
        [sDepartmentName],
        [sDepartmentCode],
        [bIsActive],
        [dtCreated],
        [dtUpdated],
        [iCreatedBy],
        [iUpdatedBy]
    )
    VALUES
        (@ZoneId, N'Land Acquisition & Legal Title',         N'CAT-01', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Regulatory Approvals & Compliance',      N'CAT-02', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Architecture, Engineering & Design',     N'CAT-03', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Procurement, Contracts & Construction',  N'CAT-04', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Sales, CRM & Customer Documentation',    N'CAT-05', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Leasing & Commercial Management',        N'CAT-06', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Finance, Banking & Taxation',            N'CAT-07', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Marketing & Channel Partners',           N'CAT-08', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Facility Management & Society Handover', N'CAT-09', 1, @Now, @Now, @UserId, @UserId),
        (@ZoneId, N'Corporate, HR & Internal Admin',         N'CAT-10', 1, @Now, @Now, @UserId, @UserId);

    -- ------------------------------------------------------------------------
    -- 5. Insert Sub-Categories into [master].[Category] (1.1 .. 10.2)
    -- ------------------------------------------------------------------------
    ;WITH SubCategories AS
    (
        SELECT * FROM (VALUES
            -- CAT-01: Land Acquisition & Legal Title
            (1,  N'CAT-01', N'Title & Ownership',                  N'Mother Deeds, Sale Deeds, Gift/Partition Deeds, Mutation Entries (7/12 Extract, Khasra/Khatauni), Encumbrance Certificates (EC)'),
            (2,  N'CAT-01', N'Due Diligence',                      N'Legal Search Reports (30-year title search), Public Notices & Newspaper Clippings, Litigation & Court Stay Orders'),
            (3,  N'CAT-01', N'Agreements & Power of Attorney',     N'Memorandum of Understanding (MoU), Joint Development Agreements (JDA), General Power of Attorney (GPA), Land Aggregator Agreements'),
            (4,  N'CAT-01', N'Land Conversion & Revenue',          N'Change of Land Use (CLU) / Non-Agricultural (NA) Order, Land Acquisition Awards, Revenue Department Clearances'),

            -- CAT-02: Regulatory Approvals & Compliance
            (5,  N'CAT-02', N'RERA Compliance',                    N'Project Registration Certificates, Quarterly Progress Reports (QPR), Form 1/2/3 (Architect, Engineer, CA certificates), RERA Extension Orders'),
            (6,  N'CAT-02', N'Municipal & Town Planning',          N'Building Plan Approvals, Layout Sanctions, Commencement Certificate (CC), Plinth Check Certificate, Occupancy Certificate (OC), Completion Certificate'),
            (7,  N'CAT-02', N'Statutory NOCs',                     N'Fire Safety NOC, Environmental Clearance (EC), Airport Authority (AAI) Height Clearance, Water & Sewerage NOC, Electricity NOC, Lift NOC'),

            -- CAT-03: Architecture, Engineering & Design
            (8,  N'CAT-03', N'Architectural Drawings',             N'Master Plans, Floor Plans, Elevations, Sections, Working Drawings, As-Built Drawings (CAD/PDF)'),
            (9,  N'CAT-03', N'Structural & MEP Designs',           N'Structural Design & Load Calculations, MEP (Mechanical, Electrical, Plumbing) Drawings, HVAC & Firefighting Layouts'),
            (10, N'CAT-03', N'Surveys & Site Testing',             N'Soil Testing Reports, Topographical Surveys, Boundary Demarcation Maps, Geotechnical Reports'),

            -- CAT-04: Procurement, Contracts & Construction
            (11, N'CAT-04', N'Vendor & Contractor Management',     N'Vendor Empanelment KYC, Tender Documents & Bids, Comparative Statements, Work Orders (WO), Letters of Intent (LOI)'),
            (12, N'CAT-04', N'Material & Inventory',               N'Purchase Orders (PO), Goods Receipt Notes (GRN), Delivery Challans, Material Test Certificates (MTC - cement, steel)'),
            (13, N'CAT-04', N'Site Execution & Billing',           N'Daily Progress Reports (DPR), Hindrance Registers, Quality Control (QC) Checklists, Safety Audit Reports, Contractor RA Bills'),

            -- CAT-05: Sales, CRM & Customer Documentation
            (14, N'CAT-05', N'Pre-Sales & Booking',                N'Application / Expression of Interest (EOI) Forms, Cost Sheets, Booking Receipts, Allotment Letters'),
            (15, N'CAT-05', N'Agreements & Registration',          N'Agreement for Sale (AFS), Registered Sale Deed, Tripartite Agreements (Home Loan Banks), Power of Attorney (NRI Buyers)'),
            (16, N'CAT-05', N'Customer KYC & Correspondence',      N'PAN, Aadhaar, Passport/OCI, Demand Letters, Payment Reminders, Interest/Waiver Notes, Cancellation & Refund Letters'),
            (17, N'CAT-05', N'Unit Handover',                      N'Possession Letters, Snag Lists & Rectification Sign-offs, Key Handover Receipts, No-Dues Certificates'),

            -- CAT-06: Leasing & Commercial Management
            (18, N'CAT-06', N'Tenant Onboarding',                  N'Tenant KYC, Company Incorporation / GST Docs, Board Resolutions, Letters of Intent (LOI)'),
            (19, N'CAT-06', N'Lease & License Agreements',         N'Registered Lease Deeds, Leave & License Agreements, Fit-Out Agreements, Lock-in & Rent Escalation Addendums'),
            (20, N'CAT-06', N'Lease Compliance & Exit',            N'Stamp Duty & Registration Receipts, Security Deposit Receipts, Lease Renewal / Termination / Handover Notices'),

            -- CAT-07: Finance, Banking & Taxation
            (21, N'CAT-07', N'Project Finance & Escrow',           N'Bank Sanction Letters, Mortgage Deeds, RERA Escrow Account Statements (70/30 split), Lender NOCs (for individual flat sales)'),
            (22, N'CAT-07', N'Taxation & Statutory Challans',      N'GST Returns & Invoices, TDS Certificates (Form 16B / 26QB), Property Tax Receipts (pre-handover), Stamp Duty & Registration Challans'),
            (23, N'CAT-07', N'Accounting & Audits',                N'Customer Ledgers, Broker Commission Invoices, Project Audit Reports, Bank Guarantees'),

            -- CAT-08: Marketing & Channel Partners
            (24, N'CAT-08', N'Channel Partners (Brokers)',         N'RERA Broker Registration Certificates, Empanelment Agreements, Brokerage Slab Approvals, Payout Invoices'),
            (25, N'CAT-08', N'Marketing Collateral (RERA Archive)', N'Approved Brochures, Price Lists, Payment Plans, Floor Plan Flyers, Advertisement Creatives (RERA compliance archive)'),

            -- CAT-09: Facility Management & Society Handover
            (26, N'CAT-09', N'RWA / Society Handover',             N'Society Formation & Registration Docs, Deed of Declaration, Original Building Plans & NOCs Handover Receipt, Corpus Fund Statements'),
            (27, N'CAT-09', N'Operations & Maintenance (O&M)',     N'Annual Maintenance Contracts (AMCs - lifts, DG, STP), Building & Fire Insurance Policies, Common Area Utility Bills'),

            -- CAT-10: Corporate, HR & Internal Admin
            (28, N'CAT-10', N'Corporate & Secretarial',            N'Company Incorporation, Board Resolutions, Authorised Signatory Lists, ISO / Quality Certifications'),
            (29, N'CAT-10', N'Site & Employee Compliance',         N'PF/ESIC Challans for Site Staff, Labour Licenses, Workmen Compensation Insurance')
        ) AS v ([SortOrder], [DeptCode], [CategoryName], [Description])
    )
    INSERT INTO [master].[Category]
    (
        [sCategoryName],
        [sDescription],
        [bIsActive],
        [dtCreatedDate],
        [dtModifiedDate],
        [iDepartmentId]
    )
    SELECT
        s.[CategoryName],
        LEFT(s.[Description], @MaxDescLen),
        1,
        @Now,
        @Now,
        d.[iDepartmentId]
    FROM SubCategories s
    INNER JOIN [master].[Department] d
        ON d.[sDepartmentCode] = s.[DeptCode]
    ORDER BY s.[SortOrder];

    -- ------------------------------------------------------------------------
    -- 6. Recreate all Foreign Key constraints that were dropped before TRUNCATE
    -- ------------------------------------------------------------------------
    DECLARE @addCheckSql NVARCHAR(MAX), @addNoCheckSql NVARCHAR(MAX), @fkName SYSNAME, @parentTable NVARCHAR(512);
    SET @i = 1;
    WHILE @i <= @max
    BEGIN
        SELECT
            @addCheckSql   = [AddCheckSql],
            @addNoCheckSql = [AddNoCheckSql],
            @fkName        = [FkName],
            @parentTable   = [ParentTable]
        FROM @FKs
        WHERE [RowId] = @i;

        BEGIN TRY
            EXEC sp_executesql @addCheckSql;
        END TRY
        BEGIN CATCH
            -- If pre-existing legacy rows in referencing table had old IDs, re-attach with NOCHECK and warn
            EXEC sp_executesql @addNoCheckSql;
            PRINT N'WARNING: Recreated FK ' + @fkName + N' on ' + @parentTable + N' with NOCHECK because legacy rows reference old IDs.';
        END CATCH

        SET @i += 1;
    END

    COMMIT TRANSACTION;
    PRINT N'SUCCESS: Truncated and seeded 10 Main Categories ([master].[Department]) and 29 Sub-Categories ([master].[Category]).';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

-- Verify inserted rows
SELECT
    d.[iDepartmentId],
    d.[sDepartmentCode],
    d.[sDepartmentName],
    c.[iCategoryId],
    c.[sCategoryName],
    c.[sDescription],
    c.[bIsActive]
FROM [master].[Department] d
INNER JOIN [master].[Category] c
    ON c.[iDepartmentId] = d.[iDepartmentId]
ORDER BY d.[iDepartmentId], c.[iCategoryId];
GO
