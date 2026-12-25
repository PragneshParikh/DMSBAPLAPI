-- 25.12.2026  DMS database (BAPLDMSvad) - action-level rights upgrade.  RUN ONCE, BEFORE deploying the new API / Angular.
-- Keeps every user exactly as able as today; SuperAdmin then removes what each role should not do in /role-menu-rights.
--
-- Permission bits (RoleWiseMenuRights.Permission, BgEmployeeMenuRight.Permission):
--   View 1, Add 2, Edit 4, Delete 8, Print 16   (existing)
--   Export 32, Import 64, Approve 128, Reject 256, Job Search 512, Dispatch 1024, Verify 2048   (new)
-- No new table and no new column: the same int per page simply carries more bits.
--
-- STEP 1  preview          STEP 2  carry today's rights into the new bits (everybody)
-- STEP 3  BG employees: until today they had EVERY page and button (Angular "temporary access rule"); this gives
--         their roles full rights on every page so nothing changes for them on deployment day.
-- Each step is in its own transaction: check the counts, then COMMIT (or ROLLBACK).

SET NOCOUNT ON;

-- page -> actions it really has (generated from the Workshop button audit, same as MenuActionCatalog.cs)
IF OBJECT_ID('tempdb..#PageMask') IS NOT NULL DROP TABLE #PageMask;
CREATE TABLE #PageMask (SubMenuId int PRIMARY KEY, Mask int NOT NULL, Path nvarchar(200));
INSERT #PageMask (SubMenuId, Mask, Path) VALUES
    (3, 97, N'/location-master'),
    (5, 103, N'/workshop/item-master'),
    (7, 33, N'/api-tracking'),
    (8, 39, N'/battery-capacity-master'),
    (23, 31, N'/job-card'),
    (24, 39, N'/kit-creation'),
    (29, 559, N'/material-transfer'),
    (33, 551, N'/parts-po-list'),
    (36, 15, N'/modelwise-service-schedule'),
    (37, 39, N'/extended-battery-warranty'),
    (40, 31, N'/ffirlisting'),
    (42, 33, N'/job-card-report'),
    (51, 575, N'/repair-bill'),
    (53, 7, N'/circular'),
    (54, 97, N'/labour-master-import'),
    (55, 37, N'/labour-rate-master'),
    (56, 39, N'/complaint-master'),
    (58, 33, N'/stock-summary-detail'),
    (63, 47, N'/department-master'),
    (64, 47, N'/designation-master'),
    (66, 51, N'/free-service-claim'),
    (73, 5, N'/vehicle-info'),
    (74, 571, N'/warranty-job-card-claim'),
    (75, 47, N'/role-master'),
    (76, 47, N'/bgemployee-master'),
    (77, 63, N'/counter-bill'),
    (85, 111, N'/stock-adjustment'),
    (91, 33, N'/material-transfer-report'),
    (92, 33, N'/repair-bill-report'),
    (93, 33, N'/parts-stock-details'),
    (98, 55, N'/estimate'),
    (99, 43, N'/parts-inward'),
    (100, 47, N'/bg-role-master'),
    (106, 11, N'/ebw-invoice'),
    (111, 63, N'/ebw-report'),
    (112, 47, N'/warranty-order'),
    (113, 63, N'/warranty-invoice'),
    (115, 397, N'/uw-line-item'),
    (116, 51, N'/warranty-packaging'),
    (117, 47, N'/dispatch-master'),
    (123, 33, N'/warranty-register'),
    (125, 47, N'/department-master'),
    (126, 47, N'/designation-master'),
    (129, 1065, N'/warranty-dispatch'),
    (136, 45, N'/stock-adjustment-report'),
    (137, 105, N'/vehicle-sale-import'),
    (140, 1129, N'/vehicle-dispatch-import'),
    (142, 1, N'/'),
    (145, 385, N'/bg-free-service'),
    (146, 105, N'/jobcard-servicehistory-import'),
    (147, 49, N'/service-history'),
    (148, 33, N'/job-data'),
    (149, 33, N'/line-order-report'),
    (151, 33, N'/historical-repair-bill'),
    (152, 33, N'/historical-material-transfer'),
    (153, 39, N'/add-local-parts'),
    (154, 33, N'/historical-job-report'),
    (155, 33, N'/historical-vehicle-warranty'),
    (156, 111, N'/parts-d2d'),
    (157, 33, N'/historical-zero-hours-job-data'),
    (158, 33, N'/parts-d2d-report'),
    (159, 33, N'/new-zero-hours'),
    (160, 7, N'/b2bjobcards'),
    (161, 417, N'/ffir-verification'),
    (162, 33, N'/ffir-report'),
    (166, 33, N'/historical-free-service-claim-report'),
    (167, 97, N'/old-service-reminder'),
    (169, 33, N'/new-free-service-claim-report'),
    (170, 97, N'/service-reminder'),
    (171, 33, N'/historical-dealer-invoice-report'),
    (172, 33, N'/item-ledger'),
    (175, 33, N'/part-dispatch-report'),
    (178, 1, N'/b2c-jobcard-dashboard'),
    (179, 1, N'/b2b-jobcard-dashboard'),
    (180, 33, N'/b2b-repair-bill-list'),
    (181, 33, N'/b2b-material-transfer'),
    (182, 33, N'/stock-aging-movement'),
    (183, 33, N'/fast-slow-moving-parts'),
    (184, 47, N'/dc-info'),
    (188, 429, N'/dealer-challan-approval');

-- pages not in the list offer the old five + Export
DECLARE @Default int = 1|2|4|8|16|32;

/* ===================== STEP 1: preview ===================== */
SELECT 'RoleWiseMenuRights' AS [table], COUNT(*) AS rows_total,
       SUM(CASE WHEN Permission & 16 = 16 THEN 1 ELSE 0 END) AS rows_with_print,
       SUM(CASE WHEN Permission & 4  = 4  THEN 1 ELSE 0 END) AS rows_with_edit
FROM dbo.RoleWiseMenuRights
UNION ALL
SELECT 'BgEmployeeMenuRight', COUNT(*), SUM(CASE WHEN Permission & 16 = 16 THEN 1 ELSE 0 END), SUM(CASE WHEN Permission & 4 = 4 THEN 1 ELSE 0 END)
FROM dbo.BgEmployeeMenuRight;

/* ===================== STEP 2: today's rights -> new bits =====================
   Excel buttons used the Print/Download bit (16)          -> Export (32)
   Import buttons needed Add (2)                           -> Import (64)
   Approve / Reject / Verify / Dispatch needed Edit (4)    -> those bits
   Job Search needed View (1)                              -> Job Search (512)
   Only bits the page really offers are added.                                                      */
BEGIN TRAN;
UPDATE r SET Permission = r.Permission |
     (  ( (CASE WHEN r.Permission & 16 = 16 THEN 32  ELSE 0 END)
        | (CASE WHEN r.Permission & 2  = 2  THEN 64  ELSE 0 END)
        | (CASE WHEN r.Permission & 4  = 4  THEN 128|256|1024|2048 ELSE 0 END)
        | (CASE WHEN r.Permission & 1  = 1  THEN 512 ELSE 0 END) )
      & ISNULL(p.Mask, @Default) )          -- only ADDS bits the page offers; nothing existing is removed
FROM dbo.RoleWiseMenuRights r LEFT JOIN #PageMask p ON p.SubMenuId = r.SubMenuId
WHERE r.Permission > 0;
PRINT CONCAT('RoleWiseMenuRights rows updated: ', @@ROWCOUNT);

UPDATE r SET Permission = r.Permission |
     (  ( (CASE WHEN r.Permission & 16 = 16 THEN 32  ELSE 0 END)
        | (CASE WHEN r.Permission & 2  = 2  THEN 64  ELSE 0 END)
        | (CASE WHEN r.Permission & 4  = 4  THEN 128|256|1024|2048 ELSE 0 END)
        | (CASE WHEN r.Permission & 1  = 1  THEN 512 ELSE 0 END) )
      & ISNULL(p.Mask, @Default) )          -- only ADDS bits the page offers; nothing existing is removed
FROM dbo.BgEmployeeMenuRight r LEFT JOIN #PageMask p ON p.SubMenuId = r.SubMenuId
WHERE r.Permission > 0;
PRINT CONCAT('BgEmployeeMenuRight rows updated: ', @@ROWCOUNT);
-- check a few rows, then:
-- COMMIT;   -- or ROLLBACK;

/* ===================== STEP 2b: page ids corrected in the Angular routes (25.12.2026) =====================
   /stock-adjustment used the id of Stock Adjustment Report (136); it now uses its own MenuMaster id 85.
   Whoever had rights on 136 keeps them on 85 too, so nobody loses the Stock Adjustment page.          */
BEGIN TRAN;
INSERT dbo.RoleWiseMenuRights (RoleId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
SELECT r.RoleId, ISNULL(m.ParentMenuId, 85), 85, r.Permission, N'rights-upgrade-25.12.2026', GETDATE()
FROM dbo.RoleWiseMenuRights r
CROSS JOIN (SELECT ParentMenuId FROM dbo.MenuMaster WHERE Id = 85) m
WHERE r.SubMenuId = 136 AND r.Permission > 0
  AND NOT EXISTS (SELECT 1 FROM dbo.RoleWiseMenuRights x WHERE x.RoleId = r.RoleId AND x.SubMenuId = 85);
PRINT CONCAT('Stock Adjustment (85) rows copied from 136: ', @@ROWCOUNT);
INSERT dbo.BgEmployeeMenuRight (BgEmployeeId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
SELECT r.BgEmployeeId, ISNULL(m.ParentMenuId, 85), 85, r.Permission, N'rights-upgrade-25.12.2026', GETDATE()
FROM dbo.BgEmployeeMenuRight r
CROSS JOIN (SELECT ParentMenuId FROM dbo.MenuMaster WHERE Id = 85) m
WHERE r.SubMenuId = 136 AND r.Permission > 0
  AND NOT EXISTS (SELECT 1 FROM dbo.BgEmployeeMenuRight x WHERE x.BgEmployeeId = r.BgEmployeeId AND x.SubMenuId = 85);
PRINT CONCAT('Employee Stock Adjustment (85) rows copied from 136: ', @@ROWCOUNT);
-- COMMIT;   -- or ROLLBACK;

/* ===================== STEP 3: BG employee roles keep full access on deployment day =====================
   Roles = the roles mapped to BG employees in BG Employee Master + the 'Employee' / 'BGEmployee' roles.
   Add a location-login role name to @EmployeeRoles if its users must keep every button too.
   For each such role: every MenuMaster page with a path gets ALL the actions that page offers.
   Afterwards SuperAdmin trims each role in /role-menu-rights.                                              */
DECLARE @EmployeeRoles TABLE (RoleId nvarchar(450) PRIMARY KEY, RoleName nvarchar(256));
INSERT @EmployeeRoles (RoleId, RoleName)
SELECT DISTINCT r.Id, r.Name
FROM dbo.AspNetRoles r
WHERE r.NormalizedName IN (SELECT UPPER(LTRIM(RTRIM(m.RoleName))) FROM dbo.BgEmployeeRoleMappings m WHERE m.RoleName IS NOT NULL)
   OR r.NormalizedName IN ('EMPLOYEE', 'BGEMPLOYEE');
-- INSERT @EmployeeRoles SELECT Id, Name FROM dbo.AspNetRoles WHERE Name = N'<location role name>';

SELECT e.RoleName, COUNT(w.Id) AS pages_with_rights_today FROM @EmployeeRoles e
LEFT JOIN dbo.RoleWiseMenuRights w ON w.RoleId = e.RoleId AND w.Permission > 0
GROUP BY e.RoleName ORDER BY e.RoleName;

BEGIN TRAN;
-- existing rows: full actions of the page
UPDATE w SET Permission = w.Permission | ISNULL(p.Mask, @Default) | 1   -- adds, never removes
FROM dbo.RoleWiseMenuRights w
JOIN @EmployeeRoles e ON e.RoleId = w.RoleId
LEFT JOIN #PageMask p ON p.SubMenuId = w.SubMenuId;
PRINT CONCAT('Employee-role rows set to full: ', @@ROWCOUNT);

-- missing pages: add them (MenuId = the page's parent menu, as MenuRightsRepo saves it)
INSERT dbo.RoleWiseMenuRights (RoleId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
SELECT e.RoleId, ISNULL(m.ParentMenuId, m.Id), m.Id, ISNULL(p.Mask, @Default) | 1, N'rights-upgrade-25.12.2026', GETDATE()
FROM @EmployeeRoles e
CROSS JOIN dbo.MenuMaster m
LEFT JOIN #PageMask p ON p.SubMenuId = m.Id
WHERE m.ParentMenuId IS NOT NULL AND m.PathName IS NOT NULL AND LTRIM(RTRIM(m.PathName)) <> ''
  AND NOT EXISTS (SELECT 1 FROM dbo.RoleWiseMenuRights w WHERE w.RoleId = e.RoleId AND w.SubMenuId = m.Id);
PRINT CONCAT('Employee-role page rows added: ', @@ROWCOUNT);
-- COMMIT;   -- or ROLLBACK;
