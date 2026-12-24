SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- Ticket ownership uses BG Employee DealerCode for frontline Commando/Engineer dealer assignments
-- and ReportingTo for the direct manager chain. MappedZoneMasterIds remains for other workflows.

IF COL_LENGTH('dbo.BgEmployeeMaster', 'DesignationId') IS NULL
    ALTER TABLE dbo.BgEmployeeMaster ADD DesignationId int NULL;

IF COL_LENGTH('dbo.BgEmployeeMaster', 'MappedZoneMasterIds') IS NULL
    ALTER TABLE dbo.BgEmployeeMaster ADD MappedZoneMasterIds varchar(max) NULL;

IF NOT EXISTS (
    SELECT 1
    FROM sys.foreign_keys
    WHERE name = 'FK_BgEmployeeMaster_Designation'
      AND parent_object_id = OBJECT_ID('dbo.BgEmployeeMaster')
)
    ALTER TABLE dbo.BgEmployeeMaster
        ADD CONSTRAINT FK_BgEmployeeMaster_Designation
        FOREIGN KEY (DesignationId) REFERENCES dbo.DesignationMaster(DesignationId);

DECLARE @DmsDepartmentId int;

SELECT TOP (1) @DmsDepartmentId = DepartmentId
FROM dbo.DepartmentMaster
WHERE UPPER(LTRIM(RTRIM(Abbreviation))) = 'DMS'
   OR UPPER(LTRIM(RTRIM(DepartmentName))) = 'DMS'
ORDER BY
    CASE WHEN UPPER(LTRIM(RTRIM(Abbreviation))) = 'DMS' THEN 0 ELSE 1 END,
    DepartmentId;

IF @DmsDepartmentId IS NULL
BEGIN
    INSERT INTO dbo.DepartmentMaster
        (Abbreviation, DepartmentName, IsActive, CreatedBy, CreatedDate)
    VALUES
        ('DMS', 'DMS', 1, 'TicketHierarchySetup', GETDATE());

    SET @DmsDepartmentId = CONVERT(int, SCOPE_IDENTITY());
END
ELSE
BEGIN
    UPDATE dbo.DepartmentMaster
    SET IsActive = 1,
        ModifiedBy = 'TicketHierarchySetup',
        ModifiedDate = GETDATE()
    WHERE DepartmentId = @DmsDepartmentId
      AND IsActive = 0;
END;

DECLARE @SalesDepartmentId int =
(
    SELECT TOP (1) DepartmentId
    FROM dbo.DepartmentMaster
    WHERE IsActive = 1 AND UPPER(LTRIM(RTRIM(DepartmentName))) = 'SALES'
    ORDER BY DepartmentId
);

DECLARE @ServicesDepartmentId int =
(
    SELECT TOP (1) DepartmentId
    FROM dbo.DepartmentMaster
    WHERE IsActive = 1
      AND UPPER(LTRIM(RTRIM(DepartmentName))) IN ('SERVICE', 'SERVICES')
    ORDER BY DepartmentId
);

IF @SalesDepartmentId IS NULL
    THROW 50001, 'Active Sales department was not found in DepartmentMaster.', 1;

IF @ServicesDepartmentId IS NULL
    THROW 50002, 'Active Services department was not found in DepartmentMaster.', 1;

DECLARE @HierarchyDesignations TABLE
(
    DepartmentId int NOT NULL,
    DesignationName nvarchar(150) NOT NULL,
    Abbreviation nvarchar(50) NOT NULL
);

INSERT INTO @HierarchyDesignations (DepartmentId, DesignationName, Abbreviation)
VALUES
    (@DmsDepartmentId, N'Commando', N'DMS_COMMANDO'),
    (@DmsDepartmentId, N'TSM', N'DMS_TSM'),
    (@DmsDepartmentId, N'RSM', N'DMS_RSM'),
    (@DmsDepartmentId, N'ZSM', N'DMS_ZSM'),
    (@DmsDepartmentId, N'VP', N'DMS_VP'),
    (@SalesDepartmentId, N'Commando', N'SALES_COMMANDO'),
    (@SalesDepartmentId, N'TSM', N'SALES_TSM'),
    (@SalesDepartmentId, N'RSM', N'SALES_RSM'),
    (@SalesDepartmentId, N'ZSM', N'SALES_ZSM'),
    (@SalesDepartmentId, N'VP', N'SALES_VP');

INSERT INTO @HierarchyDesignations (DepartmentId, DesignationName, Abbreviation)
SELECT
    department.DepartmentId,
    hierarchy.DesignationName,
    CONCAT(N'SERVICES_', department.DepartmentId, N'_', hierarchy.Abbreviation)
FROM dbo.DepartmentMaster department
CROSS JOIN (VALUES
    (N'Engineer', N'ENGINEER'),
    (N'Sr Engineer', N'SR_ENGINEER'),
    (N'TSM', N'TSM'),
    (N'RSM', N'RSM'),
    (N'ZSM', N'ZSM'),
    (N'VP', N'VP')
) AS hierarchy(DesignationName, Abbreviation)
WHERE department.IsActive = 1
  AND UPPER(LTRIM(RTRIM(department.DepartmentName))) IN ('SERVICE', 'SERVICES');

UPDATE existing
SET IsActive = 1
FROM dbo.DesignationMaster existing
INNER JOIN @HierarchyDesignations hierarchy
    ON hierarchy.DepartmentId = existing.DepartmentId
   AND UPPER(LTRIM(RTRIM(hierarchy.DesignationName))) =
       UPPER(LTRIM(RTRIM(existing.DesignationName)));

INSERT INTO dbo.DesignationMaster
    (Abbreviation, DesignationName, DepartmentId, IsActive, CreatedBy, CreatedDate)
SELECT
    hierarchy.Abbreviation,
    hierarchy.DesignationName,
    hierarchy.DepartmentId,
    1,
    'TicketHierarchySetup',
    GETDATE()
FROM @HierarchyDesignations hierarchy
WHERE NOT EXISTS
(
    SELECT 1
    FROM dbo.DesignationMaster existing
    WHERE existing.DepartmentId = hierarchy.DepartmentId
      AND UPPER(LTRIM(RTRIM(existing.DesignationName))) = UPPER(hierarchy.DesignationName)
)
AND NOT EXISTS
(
    SELECT 1
    FROM dbo.DesignationMaster existing
    WHERE existing.Abbreviation = hierarchy.Abbreviation
);

COMMIT TRANSACTION;

SELECT
    department.DepartmentId,
    department.DepartmentName,
    designation.DesignationName,
    designation.Abbreviation,
    designation.IsActive
FROM dbo.DepartmentMaster department
INNER JOIN dbo.DesignationMaster designation
    ON designation.DepartmentId = department.DepartmentId
WHERE department.IsActive = 1
  AND UPPER(LTRIM(RTRIM(department.DepartmentName))) IN ('SERVICE', 'SERVICES')
  AND UPPER(LTRIM(RTRIM(designation.DesignationName))) IN
      ('ENGINEER', 'SR ENGINEER', 'TSM', 'RSM', 'ZSM', 'VP')
ORDER BY department.DepartmentId, designation.DesignationName;
