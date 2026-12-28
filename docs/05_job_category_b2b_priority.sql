-- 28.12.2026  DMS database (BAPLDMSvad) - Job Category on the job masters + B2B Priority Master
-- RUN ONCE in SSMS (one window). Safe to run again: every step checks first.
--  1. dbo.MasterJobCategory : Job Category (B2B / B2C / Both) of Job Type, Service Head, Service Type, Job Source rows
--                             (a row without an entry counts as B2C)
--  2. dbo.B2BPriorityMaster : B2B priorities (Normal / High / Urgent)
--  3. every existing Job Type / Service Head / Service Type / Job Source is tagged B2C
--  4. the B2B Job Types + Service Heads of JobCardScanner dbo.ServiceMenuMasters (5 job types, 44 service heads,
--     active rows only) are added to dbo.JobType / dbo.ServiceHead and tagged B2B
--  5. menu entry "B2B Priority Master" (/b2b-priority-master) under WorkShop > Master
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID('dbo.MasterJobCategory') IS NULL
BEGIN
    CREATE TABLE dbo.MasterJobCategory (
        Id          int IDENTITY(1,1) PRIMARY KEY,
        MasterName  nvarchar(30) NOT NULL,     -- JobType / ServiceHead / ServiceType / JobSource
        MasterId    int          NOT NULL,
        JobCategory nvarchar(10) NOT NULL CONSTRAINT DF_MasterJobCategory_Cat DEFAULT ('B2C'),
        UpdatedBy   nvarchar(450) NULL,
        UpdatedDate datetime2    NULL,
        CONSTRAINT UQ_MasterJobCategory UNIQUE (MasterName, MasterId),
        CONSTRAINT CK_MasterJobCategory_Cat CHECK (JobCategory IN ('B2B','B2C','Both'))
    );
    PRINT 'Table dbo.MasterJobCategory created.';
END

IF OBJECT_ID('dbo.B2BPriorityMaster') IS NULL
BEGIN
    CREATE TABLE dbo.B2BPriorityMaster (
        Id           int IDENTITY(1,1) PRIMARY KEY,
        PriorityName nvarchar(50) NOT NULL CONSTRAINT UQ_B2BPriorityMaster_Name UNIQUE,
        SortOrder    int NOT NULL CONSTRAINT DF_B2BPriorityMaster_Sort DEFAULT (0),
        IsActive     bit NOT NULL CONSTRAINT DF_B2BPriorityMaster_Active DEFAULT (1),
        CreatedBy    nvarchar(450) NULL,
        CreatedDate  datetime2 NOT NULL CONSTRAINT DF_B2BPriorityMaster_Created DEFAULT (GETDATE()),
        UpdatedBy    nvarchar(450) NULL,
        UpdatedDate  datetime2 NULL
    );
    INSERT dbo.B2BPriorityMaster (PriorityName, SortOrder, CreatedBy) VALUES (N'Normal', 1, N'setup'), (N'High', 2, N'setup'), (N'Urgent', 3, N'setup');
    PRINT 'Table dbo.B2BPriorityMaster created with Normal / High / Urgent.';
END

-- 3. existing rows = B2C (only rows that have no entry yet)
INSERT dbo.MasterJobCategory (MasterName, MasterId, JobCategory)
SELECT 'JobType', j.Id, 'B2C' FROM dbo.JobType j
WHERE NOT EXISTS (SELECT 1 FROM dbo.MasterJobCategory m WHERE m.MasterName = 'JobType' AND m.MasterId = j.Id);
INSERT dbo.MasterJobCategory (MasterName, MasterId, JobCategory)
SELECT 'ServiceHead', h.Id, 'B2C' FROM dbo.ServiceHead h
WHERE NOT EXISTS (SELECT 1 FROM dbo.MasterJobCategory m WHERE m.MasterName = 'ServiceHead' AND m.MasterId = h.Id);
IF OBJECT_ID('dbo.ServiceType') IS NOT NULL
    INSERT dbo.MasterJobCategory (MasterName, MasterId, JobCategory)
    SELECT 'ServiceType', s.Id, 'B2C' FROM dbo.ServiceType s
    WHERE NOT EXISTS (SELECT 1 FROM dbo.MasterJobCategory m WHERE m.MasterName = 'ServiceType' AND m.MasterId = s.Id);
IF OBJECT_ID('dbo.JobSource') IS NOT NULL
    INSERT dbo.MasterJobCategory (MasterName, MasterId, JobCategory)
    SELECT 'JobSource', s.Id, 'B2C' FROM dbo.JobSource s
    WHERE NOT EXISTS (SELECT 1 FROM dbo.MasterJobCategory m WHERE m.MasterName = 'JobSource' AND m.MasterId = s.Id);

-- 4. JobCardScanner B2B masters -> DMS (skipped when the same name is already a B2B row)
DECLARE @jt TABLE (ScannerId int, Name nvarchar(200));
INSERT @jt VALUES
    (1, N'Running Repair'),
    (2, N'Accidental'),
    (3, N'Minor'),
    (4, N'Medium'),
    (5, N'Major');
DECLARE @head TABLE (ScannerJobTypeId int, Name nvarchar(200));
INSERT @head VALUES
    (1, N'Running Repair'),
    (2, N'Accidental'),
    (3, N'Bolt/ Clip/ Nut Missing'),
    (3, N'Fuse Checks & Replacement'),
    (3, N'Horn/ Horn Switch'),
    (3, N'Main Statnd ( Damper/ Spring/ bolt missing)'),
    (3, N'Mirorr Replacement'),
    (3, N'Self Switch'),
    (3, N'Side  Statnd ( Damper/ Spring/ bolt missing)'),
    (3, N'Software Updation'),
    (4, N'Brake Lever Replacement'),
    (4, N'Brake Sensor'),
    (4, N'Brake System Damage'),
    (4, N'Brake concern'),
    (4, N'Charging Port Concern'),
    (4, N'Display Checks and Replacement'),
    (4, N'Footrest Replacement'),
    (4, N'Headlamp'),
    (4, N'Ignition Lock Set Checks & Replacement'),
    (4, N'Indicator Checks & Replacement'),
    (4, N'IoT Connectivity Concern'),
    (4, N'Key Missing'),
    (4, N'Seat Lock & Latch Assy Checks & Replacement'),
    (4, N'Stand Damage ( Main/ Side)'),
    (4, N'Throttle'),
    (4, N'Tyre ( Wheel Damage)'),
    (4, N'Tyre (Punctures/ Cut)'),
    (4, N'Tyre Replacement'),
    (4, N'USB Port'),
    (5, N'Battery Concern'),
    (5, N'Body Parts Replacement'),
    (5, N'Charger Requirement'),
    (5, N'Chassis Assy Replacement'),
    (5, N'HSRP fitment'),
    (5, N'Handle Bar Checks & Replacement'),
    (5, N'Handle Bar/ Cone Set'),
    (5, N'MCU/ BMS / MVCU Checkes & Replacement'),
    (5, N'Main Wiring Checks & Replacement'),
    (5, N'Motor Checks/ Repair/ Replacement'),
    (5, N'Multiple Parts Replacement'),
    (5, N'Suspensions'),
    (5, N'Unusual Noise from Vehicle'),
    (5, N'Vehicle Starting Concern'),
    (5, N'Vehicle Stop While Running');
DECLARE @map TABLE (ScannerId int, DmsId int);

DECLARE @sid int, @name nvarchar(200), @newId int;
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT ScannerId, Name FROM @jt ORDER BY ScannerId;
OPEN c; FETCH NEXT FROM c INTO @sid, @name;
WHILE @@FETCH_STATUS = 0
BEGIN
    SELECT @newId = j.Id FROM dbo.JobType j JOIN dbo.MasterJobCategory m ON m.MasterName = 'JobType' AND m.MasterId = j.Id AND m.JobCategory IN ('B2B','Both')
    WHERE j.JobTypeName = @name;
    IF @newId IS NULL
    BEGIN
        INSERT dbo.JobType (JobTypeName, CreatedBy, CreatedDate) VALUES (@name, N'b2b-setup', GETDATE());
        SET @newId = SCOPE_IDENTITY();
        INSERT dbo.MasterJobCategory (MasterName, MasterId, JobCategory) VALUES ('JobType', @newId, 'B2B');
    END
    INSERT @map VALUES (@sid, @newId);
    SET @newId = NULL;
    FETCH NEXT FROM c INTO @sid, @name;
END
CLOSE c; DEALLOCATE c;

DECLARE @newHeads TABLE (Id int);
INSERT dbo.ServiceHead (JobTypeId, ServiceHeadName, CreatedBy, CreatedDate)
OUTPUT inserted.Id INTO @newHeads (Id)
SELECT mp.DmsId, h.Name, N'b2b-setup', GETDATE()
FROM @head h JOIN @map mp ON mp.ScannerId = h.ScannerJobTypeId
WHERE NOT EXISTS (SELECT 1 FROM dbo.ServiceHead s JOIN dbo.MasterJobCategory m ON m.MasterName = 'ServiceHead' AND m.MasterId = s.Id AND m.JobCategory IN ('B2B','Both')
                  WHERE s.JobTypeId = mp.DmsId AND s.ServiceHeadName = h.Name);
INSERT dbo.MasterJobCategory (MasterName, MasterId, JobCategory) SELECT 'ServiceHead', Id, 'B2B' FROM @newHeads;
DECLARE @headCount int = (SELECT COUNT(*) FROM @newHeads);
PRINT CONCAT('B2B service heads added: ', @headCount);

-- 5. menu entry (WorkShop > Master)
IF NOT EXISTS (SELECT 1 FROM dbo.MenuMaster WHERE PathName = '/b2b-priority-master')
BEGIN
    INSERT dbo.MenuMaster (MenuName, ParentMenuId, PathName, SerialNo, ModuleName, CreatedBy, CreatedDate)
    VALUES (N'B2B Priority Master', 1, N'/b2b-priority-master', 38, N'workshop', N'b2b-setup', GETDATE());
    PRINT CONCAT('Menu "B2B Priority Master" added, Id = ', SCOPE_IDENTITY());
END

COMMIT;

-- check
SELECT m.JobCategory, COUNT(*) AS JobTypes FROM dbo.JobType j JOIN dbo.MasterJobCategory m ON m.MasterName='JobType' AND m.MasterId=j.Id GROUP BY m.JobCategory;
SELECT m.JobCategory, COUNT(*) AS ServiceHeads FROM dbo.ServiceHead h JOIN dbo.MasterJobCategory m ON m.MasterName='ServiceHead' AND m.MasterId=h.Id GROUP BY m.JobCategory;
SELECT * FROM dbo.B2BPriorityMaster ORDER BY SortOrder;
SELECT Id, MenuName, PathName FROM dbo.MenuMaster WHERE PathName = '/b2b-priority-master';
