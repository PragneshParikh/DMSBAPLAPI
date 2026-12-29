-- 29.12.2026 Lot Inspection (SubMenuId 18): "Open inspection details" (4096) and "Save inspection (details page)" (8192)
-- are now separate rights. Before this, both buttons used Edit (4). Run ONCE: whoever had Edit on Lot Inspection gets both
-- new rights, so nothing that worked yesterday stops. Adds bits only, never removes.
UPDATE dbo.RoleWiseMenuRights     SET Permission = Permission | 4096 | 8192 WHERE SubMenuId = 18 AND (Permission & 4) = 4;
PRINT CONCAT('Role rows updated: ', @@ROWCOUNT);
IF OBJECT_ID('dbo.BgEmployeeMenuRight') IS NOT NULL
    UPDATE dbo.BgEmployeeMenuRight     SET Permission = Permission | 4096 | 8192 WHERE SubMenuId = 18 AND (Permission & 4) = 4;
IF OBJECT_ID('dbo.DealerEmployeeMenuRight') IS NOT NULL
    UPDATE dbo.DealerEmployeeMenuRight SET Permission = Permission | 4096 | 8192 WHERE SubMenuId = 18 AND (Permission & 4) = 4;
