-- =====================================================================================================
-- 14_menu_active.sql   (02.01.2027)
-- Run ONCE on the DMS database BEFORE deploying the API of 02.01.2027. Safe to run again.
-- MenuMaster.IsActive: 0 = menu hidden from the sidebar for every user (SuperAdmin too). Rights are kept.
-- Switched in Role Menu Rights (Active switch on each page / group).
-- =====================================================================================================
SET NOCOUNT ON;
IF COL_LENGTH('dbo.MenuMaster', 'IsActive') IS NULL
BEGIN
    ALTER TABLE dbo.MenuMaster ADD IsActive BIT NOT NULL CONSTRAINT DF_MenuMaster_IsActive DEFAULT (1);
    PRINT 'Added MenuMaster.IsActive (all menus active)';
END
GO
-- Requested 02.01.2027: hide B2B Repair Bill List and B2B Material Transfer List
UPDATE dbo.MenuMaster SET IsActive = 0, UpdatedBy = 'SQL14', UpdatedDate = GETDATE()
WHERE PathName IN ('/b2b-repair-bill-list', '/b2b-material-transfer', 'b2b-repair-bill-list', 'b2b-material-transfer');
PRINT CONCAT(@@ROWCOUNT, ' menu(s) set inactive');
SELECT Id, MenuName, PathName, IsActive FROM dbo.MenuMaster WHERE PathName LIKE '%b2b-repair-bill-list%' OR PathName LIKE '%b2b-material-transfer%';
