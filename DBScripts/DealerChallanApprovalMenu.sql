/*
    Adds the DC Info Approval page under the BG Warranty menu.
    SuperAdmins, General Managers, VPs, RSMs, and ZSMs can view it.
    Only General Managers and VPs can approve or reject; TSMs cannot access it.
    Menu id 188 is reserved by the Angular route; update both together if it is occupied.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @SubMenuId int = 188;
DECLARE @ParentMenuId int;
DECLARE @ParentCount int;
DECLARE @SerialNo int;

SELECT @ParentCount = COUNT(*), @ParentMenuId = MIN(Id)
FROM dbo.MenuMaster
WHERE UPPER(REPLACE(LTRIM(RTRIM(MenuName)), N' ', N'')) = N'BGWARRANTY';

IF @ParentCount <> 1
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50011, 'Expected exactly one BG Warranty menu in MenuMaster; resolve the menu tree before running this script.', 1;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE Id = @SubMenuId
      AND (PathName IS NULL OR PathName <> '/dealer-challan-approval')
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50012, 'MenuMaster id 188 is already assigned to another page; update the Angular route and script together.', 1;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE PathName = '/dealer-challan-approval'
      AND Id <> @SubMenuId
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50013, 'A DC Info Approval menu already exists under a different id; update the Angular route to that id.', 1;
END;

IF NOT EXISTS (SELECT 1 FROM dbo.MenuMaster WHERE Id = @SubMenuId)
BEGIN
    SELECT @SerialNo = ISNULL(MAX(SerialNo), 0) + 1
    FROM dbo.MenuMaster
    WHERE ParentMenuId = @ParentMenuId;

    SET IDENTITY_INSERT dbo.MenuMaster ON;
    INSERT INTO dbo.MenuMaster
        (Id, MenuName, ParentMenuId, PathName, SerialNo, ModuleName, CreatedBy, CreatedDate)
    VALUES
        (@SubMenuId, 'DC Info Approval', @ParentMenuId, '/dealer-challan-approval',
         @SerialNo, 'WorkShop', 'DealerChallanApprovalSetup', GETDATE());
    SET IDENTITY_INSERT dbo.MenuMaster OFF;
END
ELSE
BEGIN
    UPDATE dbo.MenuMaster
    SET MenuName = 'DC Info Approval',
        ParentMenuId = @ParentMenuId,
        PathName = '/dealer-challan-approval',
    ModuleName = 'WorkShop',
        UpdatedBy = 'DealerChallanApprovalSetup',
        UpdatedDate = GETDATE()
    WHERE Id = @SubMenuId;
END;

-- The previous setup also exposed the approval page to all Sales, Service,
-- and BG Employee logins. These roles are not approvers or read-only viewers.
UPDATE rights
SET Permission = 0,
    UpdatedBy = 'DealerChallanApprovalSetup',
    UpdatedDate = GETDATE()
FROM dbo.RoleWiseMenuRights rights
JOIN dbo.AspNetRoles role ON role.Id = rights.RoleId
WHERE rights.SubMenuId = @SubMenuId
  AND role.NormalizedName IN
      ('BGEMPLOYEE', 'SERVICE', 'SERVICES', 'SALES', 'TSM', 'TERRITORYSALESMANAGER');

UPDATE rights
SET MenuId = @ParentMenuId,
    Permission = CASE
        WHEN role.NormalizedName IN ('ADMIN', 'SUPERADMIN') THEN 31
        WHEN role.NormalizedName IN ('GM', 'GENERALMANAGER', 'VP', 'VICEPRESIDENT',
                                     'NATIONALHEAD', 'DMS_VP', 'SALES_VP') THEN 5
        ELSE 1
    END,
    UpdatedBy = 'DealerChallanApprovalSetup',
    UpdatedDate = GETDATE()
FROM dbo.RoleWiseMenuRights rights
JOIN dbo.AspNetRoles role ON role.Id = rights.RoleId
WHERE rights.SubMenuId = @SubMenuId
  AND role.NormalizedName IN
      ('ADMIN', 'SUPERADMIN', 'GM', 'GENERALMANAGER',
       'RSM', 'REGIONALSALESMANAGER', 'DMS_RSM', 'SALES_RSM',
       'ZSM', 'ZONALSALESMANAGER', 'DMS_ZSM', 'SALES_ZSM',
       'VP', 'VICEPRESIDENT', 'NATIONALHEAD', 'DMS_VP', 'SALES_VP');

INSERT INTO dbo.RoleWiseMenuRights
    (RoleId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
SELECT role.Id,
       @ParentMenuId,
       @SubMenuId,
       CASE
           WHEN role.NormalizedName IN ('ADMIN', 'SUPERADMIN') THEN 31
           WHEN role.NormalizedName IN ('GM', 'GENERALMANAGER', 'VP', 'VICEPRESIDENT',
                                        'NATIONALHEAD', 'DMS_VP', 'SALES_VP') THEN 5
           ELSE 1
       END,
       'DealerChallanApprovalSetup',
       GETDATE()
FROM dbo.AspNetRoles role
WHERE role.NormalizedName IN
      ('ADMIN', 'SUPERADMIN', 'GM', 'GENERALMANAGER',
       'RSM', 'REGIONALSALESMANAGER', 'DMS_RSM', 'SALES_RSM',
       'ZSM', 'ZONALSALESMANAGER', 'DMS_ZSM', 'SALES_ZSM',
       'VP', 'VICEPRESIDENT', 'NATIONALHEAD', 'DMS_VP', 'SALES_VP')
  AND NOT EXISTS
  (
      SELECT 1
      FROM dbo.RoleWiseMenuRights existing
      WHERE existing.RoleId = role.Id
        AND existing.SubMenuId = @SubMenuId
  );

COMMIT TRANSACTION;
