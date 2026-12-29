-- 29.12.2026 Sub-screen rights: every add / edit / detail / print screen of a page gets its OWN row in Role Menu Rights
-- (View / Add / Edit / Delete / Print / Export + the page's buttons), checked by the app and the API.
--   1. MenuMaster.IsScreen column (screens are never sidebar links)
--   2. one MenuMaster row per screen (ParentMenuId = the page, PathName = the app route) - the page's own route is skipped
--   3. today's rights of the page are COPIED to each new screen (roles, BG employees, designations, dealer employees),
--      so nobody loses access; afterwards untick per screen as needed.
-- Safe to run again (adds only what is missing). RUN THIS BEFORE STARTING THE NEW API BUILD.
SET NOCOUNT ON;

IF COL_LENGTH('dbo.MenuMaster', 'IsScreen') IS NULL
    ALTER TABLE dbo.MenuMaster ADD IsScreen bit NOT NULL CONSTRAINT DF_MenuMaster_IsScreen DEFAULT (0);
GO

DECLARE @Screens TABLE (ParentId int, PathName varchar(1000), Label nvarchar(200));
INSERT @Screens (ParentId, PathName, Label) VALUES
    (17, '/vehicle-po', N'Vehicle Po'),
    (17, '/vehicle-po/:ponumber', N'Vehicle Po (Details)'),
    (17, '/vehicle-po-list', N'Vehicle Po List'),
    (18, '/lotinspection', N'Lotinspection'),
    (18, '/lot-inspection-details/:invoiceNo', N'Lot Inspection Details (Details)'),
    (19, '/receipt-entry', N'Receipt Entry'),
    (19, '/receipt-entry/add', N'Add'),
    (19, '/receipt-entry/edit/:id', N'Edit'),
    (20, '/customer-ledger', N'Customer Ledger'),
    (20, '/customer-ledger/:id', N'Customer Ledger (Details)'),
    (22, '/add-vehicle-sale-bill/delivery-certificate/:id', N'Delivery Certificate'),
    (22, '/proforma-invoice', N'Proforma Invoice'),
    (22, '/form22-certificate/:saleBillId/:chassisNo', N'Form22 Certificate (Details)'),
    (22, '/delivery-checkList/:saleBillId', N'Delivery Check List (Details)'),
    (22, '/delivery-slip', N'Delivery Slip'),
    (22, '/sale-Letter/:saleBillNo', N'Sale Letter (Details)'),
    (22, '/delivery-certificate', N'Delivery Certificate'),
    (23, '/job-card', N'Job Card'),
    (23, '/job-card-addForm/:test', N'Job Card Add Form (Details)'),
    (24, '/kit-creation', N'Kit Creation'),
    (24, '/kit-creation/:id', N'Kit Creation (Details)'),
    (26, '/prefix', N'Prefix'),
    (26, '/prefix/:id', N'Prefix (Details)'),
    (27, '/vehicle-sale-bill/edit/:id', N'Edit'),
    (27, '/vehicle-sale-bill/add', N'Add'),
    (27, '/vehicle-sale-bill', N'Vehicle Sale Bill'),
    (27, '/add-vehicle-sale-bill/performaInvoice/:saleBillNo', N'Performa Invoice'),
    (29, '/material-transfer', N'Material Transfer'),
    (29, '/material-transfer/add', N'Add'),
    (29, '/material-transfer/:id', N'Material Transfer (Details)'),
    (33, '/parts-po-list', N'Parts Po List'),
    (33, '/parts-po', N'Parts Po'),
    (33, '/parts-po/:ponumber', N'Parts Po (Details)'),
    (34, '/oemmodel-warranty', N'Oemmodel Warranty'),
    (34, '/oemmodel-warranty/add', N'Add'),
    (34, '/oemmodel-warranty/edit/:id', N'Edit'),
    (35, '/city-master', N'City Master'),
    (35, '/city-master/add', N'Add'),
    (35, '/city-master/edit/:id', N'Edit'),
    (37, '/extended-battery-warranty', N'Extended Battery Warranty'),
    (37, '/extended-battery-warranty/:id', N'Extended Battery Warranty (Details)'),
    (40, '/ffir', N'Ffir'),
    (40, '/ffir/:id', N'Ffir (Details)'),
    (40, '/ffirlisting', N'Ffirlisting'),
    (40, '/ffir-print/:id', N'Ffir Print (Details)'),
    (48, '/hsrp-order', N'Hsrp Order'),
    (48, '/hsrp-order/:id', N'Hsrp Order (Details)'),
    (48, '/hsrp-order-list', N'Hsrp Order List'),
    (48, '/hsrp-inward', N'Hsrp Inward'),
    (49, '/employee', N'Employee'),
    (49, '/employee/add', N'Add'),
    (49, '/employee/edit/:id', N'Edit'),
    (51, '/repair-bill', N'Repair Bill'),
    (51, '/repair-bill-list', N'Repair Bill List'),
    (51, '/repair-bill/:id', N'Repair Bill (Details)'),
    (51, '/repair-bill-performa/:repairBillId', N'Repair Bill Performa (Details)'),
    (51, '/repair-bill-invoice/:id', N'Repair Bill Invoice (Details)'),
    (57, '/add-vehicle-stock-transfer', N'Add Vehicle Stock Transfer'),
    (57, '/vehicle-stock-transfer', N'Vehicle Stock Transfer'),
    (57, '/vehicle-stock-transfer/edit/:id', N'Edit'),
    (61, '/vehicle-sale-d2d-report', N'Vehicle Sale D2d Report'),
    (61, '/vehicle-sale-bill-report', N'Vehicle Sale Bill Report'),
    (63, '/department-master', N'Department Master'),
    (63, '/department-master/add', N'Add'),
    (63, '/department-master/edit/:id', N'Edit'),
    (64, '/designation-master', N'Designation Master'),
    (64, '/designation-master/add', N'Add'),
    (64, '/designation-master/edit/:id', N'Edit'),
    (66, '/free-service-claim', N'Free Service Claim'),
    (66, '/free-service-claim/:id', N'Free Service Claim (Details)'),
    (67, '/free-service-rate', N'Free Service Rate'),
    (67, '/free-service-rate/:id', N'Free Service Rate (Details)'),
    (74, '/warranty-job-card-claim', N'Warranty Job Card Claim'),
    (74, '/warranty-claim-list', N'Warranty Claim List'),
    (75, '/role-master', N'Role Master'),
    (75, '/role-master/add', N'Add'),
    (75, '/role-master/edit/:id', N'Edit'),
    (76, '/bgemployee-master', N'Bgemployee Master'),
    (76, '/bgemployee-master/add', N'Add'),
    (76, '/bgemployee-master/edit/:id', N'Edit'),
    (77, '/counter-bill', N'Counter Bill'),
    (77, '/counter-bill/edit', N'Edit'),
    (77, '/add-counter-bill', N'Add Counter Bill'),
    (77, '/print-counter-bill/:id', N'Print Counter Bill (Details)'),
    (87, '/vehicle-quotation', N'Vehicle Quotation'),
    (87, '/vehicle-quotation/add', N'Add'),
    (87, '/vehicle-quotation/edit/:id', N'Edit'),
    (98, '/estimate', N'Estimate'),
    (98, '/estimate/add', N'Add'),
    (98, '/estimate/edit/:id', N'Edit'),
    (99, '/parts-inward', N'Parts Inward'),
    (99, '/parts-inward/:invoiceNo', N'Parts Inward (Details)'),
    (100, '/bg-role-master', N'Bg Role Master'),
    (100, '/bg-role-master/add', N'Add'),
    (100, '/bg-role-master/edit/:id', N'Edit'),
    (101, '/dealer-creation-manager', N'Dealer Creation Manager'),
    (101, '/dealer-menu-access/:dealerId', N'Dealer Menu Access (Details)'),
    (101, '/location-edit/:locationId', N'Location Edit (Details)'),
    (106, '/ebw-invoice/:id', N'Ebw Invoice (Details)'),
    (106, '/ebw-invoice', N'Ebw Invoice'),
    (111, '/ebw-report', N'Ebw Report'),
    (111, '/ebw-invoice-list', N'Ebw Invoice List'),
    (112, '/warranty-order', N'Warranty Order'),
    (112, '/warranty-order-list', N'Warranty Order List'),
    (113, '/warranty-invoice', N'Warranty Invoice'),
    (113, '/warranty-invoice-list', N'Warranty Invoice List'),
    (116, '/warranty-packaging', N'Warranty Packaging'),
    (116, '/warranty-packaging-list', N'Warranty Packaging List'),
    (129, '/warranty-dispatch', N'Warranty Dispatch'),
    (129, '/warranty-dispatch/:id', N'Warranty Dispatch (Details)'),
    (129, '/warranty-dispatch-list', N'Warranty Dispatch List'),
    (136, '/stock-bill-list', N'Stock Bill List'),
    (136, '/stock-adjustment-report', N'Stock Adjustment Report'),
    (153, '/add-local-parts', N'Add Local Parts'),
    (153, '/workshop/add-local-parts', N'Add Local Parts'),
    (153, '/add-local-parts-transactions', N'Add Local Parts Transactions'),
    (156, '/parts-d2d', N'Parts D2d'),
    (156, '/parts-d2d-transactions', N'Parts D2d Transactions'),
    (160, '/b2bjobcards', N'B2bjobcards'),
    (160, '/b2bjobcards/add', N'Add'),
    (160, '/b2bjobcards/:id', N'B2bjobcards (Details)'),
    (160, '/job-card-addForm/b2b', N'B2b'),
    (160, '/ffir-b2b/:id', N'Ffir B2b (Details)');

DECLARE @New TABLE (ScreenId int, ParentId int);

INSERT dbo.MenuMaster (menuName, parentMenuId, pathName, serialNo, moduleName, IsScreen, CreatedBy, CreatedDate)
OUTPUT inserted.id, inserted.parentMenuId INTO @New (ScreenId, ParentId)
SELECT LEFT(CONCAT(p.menuName, ' > ', s.Label), 500), p.id, s.PathName,
       ROW_NUMBER() OVER (PARTITION BY p.id ORDER BY s.PathName), p.moduleName, 1, 'SQL-08', GETDATE()
FROM @Screens s
JOIN dbo.MenuMaster p ON p.id = s.ParentId AND p.IsScreen = 0
WHERE LOWER(CASE WHEN LEFT(LTRIM(ISNULL(p.pathName, '')), 1) = '/' THEN RTRIM(LTRIM(p.pathName)) ELSE '/' + LTRIM(ISNULL(p.pathName, '')) END) <> LOWER(s.PathName)
  AND NOT EXISTS (SELECT 1 FROM dbo.MenuMaster x WHERE x.parentMenuId = p.id AND LOWER(x.pathName) = LOWER(s.PathName));
PRINT CONCAT('Screens added: ', @@ROWCOUNT);

-- copy the page's current rights to its new screens (MenuId = the page)
INSERT dbo.RoleWiseMenuRights (RoleId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
SELECT r.RoleId, n.ParentId, n.ScreenId, MAX(r.Permission), 'SQL-08', GETDATE()
FROM @New n JOIN dbo.RoleWiseMenuRights r ON r.SubMenuId = n.ParentId
GROUP BY r.RoleId, n.ParentId, n.ScreenId;
PRINT CONCAT('Role rights copied: ', @@ROWCOUNT);

IF EXISTS (SELECT 1 FROM @New)
BEGIN
    CREATE TABLE #N (ScreenId int, ParentId int);
    INSERT #N SELECT ScreenId, ParentId FROM @New;
    IF OBJECT_ID('dbo.BgEmployeeMenuRight') IS NOT NULL
        EXEC (N'INSERT dbo.BgEmployeeMenuRight (BgEmployeeId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
               SELECT r.BgEmployeeId, n.ParentId, n.ScreenId, r.Permission, ''SQL-08'', GETDATE() FROM #N n JOIN dbo.BgEmployeeMenuRight r ON r.SubMenuId = n.ParentId');
    IF OBJECT_ID('dbo.BgDesignationMenuRight') IS NOT NULL
        EXEC (N'INSERT dbo.BgDesignationMenuRight (DesignationId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
               SELECT r.DesignationId, n.ParentId, n.ScreenId, r.Permission, ''SQL-08'', GETDATE() FROM #N n JOIN dbo.BgDesignationMenuRight r ON r.SubMenuId = n.ParentId');
    IF OBJECT_ID('dbo.DealerEmployeeMenuRight') IS NOT NULL
        EXEC (N'INSERT dbo.DealerEmployeeMenuRight (EmployeeId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
               SELECT r.EmployeeId, n.ParentId, n.ScreenId, r.Permission, ''SQL-08'', GETDATE() FROM #N n JOIN dbo.DealerEmployeeMenuRight r ON r.SubMenuId = n.ParentId');
    DROP TABLE #N;
END

-- check
SELECT p.menuName AS Page, s.id AS ScreenId, s.menuName AS Screen, s.pathName
FROM dbo.MenuMaster s JOIN dbo.MenuMaster p ON p.id = s.parentMenuId
WHERE s.IsScreen = 1 ORDER BY p.menuName, s.serialNo;
