-- =====================================================================================================
-- 13_vehicle_master_estimate.sql   (01.01.2027)
-- Run ONCE on the DMS database BEFORE deploying the API of 01.01.2027. Safe to run again.
--
-- 1. ChassisComponentLog : every change of a battery / motor / charger / controller / converter slot
--    (Vehicle Info Update, job card). The job card and estimate show, per component type, the slot that
--    was changed LAST (e.g. Battery 3 replaced last -> Battery 3 on the job card). No log yet = slot 1.
-- 2. ChassisInsurance    : insurance for a vehicle that has no DMS sale bill (old / Cogxim vehicles).
--    Vehicles with a sale bill keep insurance in VehicleSaleBillDetails (VDN form) as before.
-- 3. EstimateDetail.IssueType : Paid / U/W / FOC on every estimate part and labour line.
-- =====================================================================================================
SET NOCOUNT ON;

IF OBJECT_ID('dbo.ChassisComponentLog', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChassisComponentLog
    (
        Id            INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ChassisComponentLog PRIMARY KEY,
        ChassisNo     VARCHAR(50)   NOT NULL,
        ComponentType VARCHAR(20)   NOT NULL,   -- Battery | Motor | Charger | Controller | Converter
        OrderNo       INT           NOT NULL,   -- slot 1..4
        OldNo         NVARCHAR(100) NULL,
        ComponentNo   NVARCHAR(100) NULL,
        Source        VARCHAR(30)   NULL,       -- VehicleInfo | JobCard
        ChangedBy     NVARCHAR(100) NULL,
        ChangedOn     DATETIME      NOT NULL CONSTRAINT DF_ChassisComponentLog_ChangedOn DEFAULT (GETDATE())
    );
    PRINT 'Created dbo.ChassisComponentLog';
END
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ChassisComponentLog_Chassis' AND object_id = OBJECT_ID('dbo.ChassisComponentLog'))
    CREATE INDEX IX_ChassisComponentLog_Chassis ON dbo.ChassisComponentLog (ChassisNo, ComponentType, ChangedOn DESC);

IF OBJECT_ID('dbo.ChassisInsurance', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChassisInsurance
    (
        ChassisNo         VARCHAR(50)   NOT NULL CONSTRAINT PK_ChassisInsurance PRIMARY KEY,
        InsNo             NVARCHAR(100) NULL,
        InsStartDate      DATETIME      NULL,
        InsExpDate        DATETIME      NULL,
        InsuranceLedgerId INT           NULL,
        UpdatedBy         NVARCHAR(100) NULL,
        UpdatedDate       DATETIME      NOT NULL CONSTRAINT DF_ChassisInsurance_UpdatedDate DEFAULT (GETDATE())
    );
    PRINT 'Created dbo.ChassisInsurance';
END

IF COL_LENGTH('dbo.EstimateDetail', 'IssueType') IS NULL
BEGIN
    ALTER TABLE dbo.EstimateDetail ADD IssueType VARCHAR(10) NULL;
    PRINT 'Added EstimateDetail.IssueType';
END
GO
UPDATE dbo.EstimateDetail SET IssueType = 'Paid' WHERE IssueType IS NULL;
PRINT 'Done';
