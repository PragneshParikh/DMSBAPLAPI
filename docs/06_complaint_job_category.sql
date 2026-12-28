-- 28.12.2026  DMS database (BAPLDMSvad) - Job Category on Complaint Master (run AFTER 05_job_category_b2b_priority.sql)
-- RUN ONCE in SSMS (one window). Safe to run again.
--  1. every existing Complaint Master row is tagged B2C
--  2. the 55 active complaints of JobCardScanner dbo.ComplaintMasters are added to dbo.ComplaintMaster (active, no group)
--     and tagged B2B (skipped when the same name is already a B2B row)
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID('dbo.MasterJobCategory') IS NULL
    THROW 50001, 'Run docs/05_job_category_b2b_priority.sql first.', 1;

INSERT dbo.MasterJobCategory (MasterName, MasterId, JobCategory)
SELECT 'Complaint', c.Id, 'B2C' FROM dbo.ComplaintMaster c
WHERE NOT EXISTS (SELECT 1 FROM dbo.MasterJobCategory m WHERE m.MasterName = 'Complaint' AND m.MasterId = c.Id);

DECLARE @b2b TABLE (Name nvarchar(300));
INSERT @b2b VALUES
    (N'C12 MAX 3.0 /RUV SWITCH HORN'),
    (N'BRAKE LEVER LH'),
    (N'FR.BRAKE SHOE/RR.BRAKE SHOE'),
    (N'SWITCH SELF START'),
    (N'FRONT FORK ASSEMBLY WITH BELLOW AND CLAMP'),
    (N'IGNITION LOCK + DOOR LOCK SET'),
    (N'TYRE 3.00-10 42J ENERGY RIDE EV TL'),
    (N'RUV / D15 / C12 MIRROR ASSY LH'),
    (N'BRAKE LEVER RH'),
    (N'RUV / D15 / C12 MIRROR ASSY RH'),
    (N'RUV BRAKE SWITCH'),
    (N'C12 MAX 3.0 /RUV SWITCH HIGH-LOW BEAM'),
    (N'PANEL INNER'),
    (N'C12 MAX 3.0 /RUV SWITCH INDICATOR'),
    (N'RUV SIDE STAND SPRING'),
    (N'DIU Flashing/ U0000'),
    (N'Motor Repair /Replacement'),
    (N'General Check-up/Issue'),
    (N'Front / Rear Tyre'),
    (N'Electrical Accessories'),
    (N'Battery General Enquiry'),
    (N'Front /RearBrake Assembly general Complain'),
    (N'Accidental'),
    (N'VCU Replacement'),
    (N'Wiring harness Replacement'),
    (N'Motor Repair'),
    (N'Battery Repair'),
    (N'Charger General Enquiry'),
    (N'Battery Repair /Replacement'),
    (N'All Type Loose Connection Check up'),
    (N'Motor General Enquiry'),
    (N'Charger Repair /Replacement'),
    (N'PP Parts'),
    (N'Sofware Issue'),
    (N'Aux Battery Replacement'),
    (N'Throttle Replacement'),
    (N'Ignition Switch assembly General Complain'),
    (N'Charger Repair'),
    (N'Controller Replacement'),
    (N'Instrument Cluster Replacement'),
    (N'Front/Rear suspension Replacement'),
    (N'Ignition Lock Repair / Replacement'),
    (N'Side / Main Stand'),
    (N'DC-DC Replacement'),
    (N'Handler Bar Replacement'),
    (N'Chassis Replacement'),
    (N'Tyre Replacement'),
    (N'DOCK Terminal Overheat'),
    (N'DIU S/W Concern'),
    (N'DIU Wire Cut'),
    (N'DOCK Terminal Burnt'),
    (N'General Check Up'),
    (N'Main Wiring Harness Rat Bite'),
    (N'Handlebar Wobbling'),
    (N'Motor Wobbling');

DECLARE @new TABLE (Id int);
INSERT dbo.ComplaintMaster (ComplaintName, GroupName, Status, CreatedBy, CreatedDate)
OUTPUT inserted.Id INTO @new (Id)
SELECT b.Name, NULL, 1, N'b2b-setup', GETDATE()
FROM @b2b b
WHERE NOT EXISTS (SELECT 1 FROM dbo.ComplaintMaster c
                  JOIN dbo.MasterJobCategory m ON m.MasterName = 'Complaint' AND m.MasterId = c.Id AND m.JobCategory IN ('B2B','Both')
                  WHERE c.ComplaintName = b.Name);
INSERT dbo.MasterJobCategory (MasterName, MasterId, JobCategory) SELECT 'Complaint', Id, 'B2B' FROM @new;
DECLARE @added int = (SELECT COUNT(*) FROM @new);
PRINT CONCAT('B2B complaints added: ', @added);

COMMIT;

-- check
SELECT m.JobCategory, COUNT(*) AS Complaints
FROM dbo.ComplaintMaster c JOIN dbo.MasterJobCategory m ON m.MasterName = 'Complaint' AND m.MasterId = c.Id
GROUP BY m.JobCategory;
