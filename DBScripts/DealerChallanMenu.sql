/*
    Adds the DC Info page under the top-level Services menu.
    Run against the DMS database used by BapldmsvadContext, separately from
    SupportTickets.sql (which provisions ticket storage in the identity database).

    Menu id 184 is reserved by the Angular route. If it is already in use,
    stop and update the route and script together rather than attaching rights
    to an unrelated page. Admin/SuperAdmin receive full access; Service roles
    receive View and Create access.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @SubMenuId int = 184;
DECLARE @ParentMenuId int;
DECLARE @ServicesRootCount int;
DECLARE @SerialNo int;

SELECT @ServicesRootCount = COUNT(*), @ParentMenuId = MIN(Id)
FROM dbo.MenuMaster
WHERE ParentMenuId IS NULL
  AND LOWER(LTRIM(RTRIM(MenuName))) = 'services';

IF @ServicesRootCount <> 1
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50001, 'Expected exactly one top-level Services menu in MenuMaster; resolve the menu tree before running this script.', 1;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE Id = @SubMenuId
      AND (PathName IS NULL OR PathName <> '/dc-info')
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50002, 'MenuMaster id 184 is already assigned to another page; update the Angular route and script together.', 1;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE PathName = '/dc-info'
      AND Id <> @SubMenuId
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50003, 'A DC Info menu row already exists under a different id; update the Angular route to that id.', 1;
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
        (@SubMenuId, 'DC Info', @ParentMenuId, '/dc-info', @SerialNo, 'WorkShop', 'DealerChallanSetup', GETDATE());
    SET IDENTITY_INSERT dbo.MenuMaster OFF;
END
ELSE
BEGIN
    UPDATE dbo.MenuMaster
    SET MenuName = 'DC Info',
        ParentMenuId = @ParentMenuId,
        PathName = '/dc-info',
        ModuleName = 'WorkShop',
        UpdatedBy = 'DealerChallanSetup',
        UpdatedDate = GETDATE()
    WHERE Id = @SubMenuId;
END;

UPDATE rights
SET MenuId = @ParentMenuId,
    Permission = CASE
        WHEN role.NormalizedName IN ('ADMIN', 'SUPERADMIN') THEN 31
        ELSE 3
    END,
    UpdatedBy = 'DealerChallanSetup',
    UpdatedDate = GETDATE()
FROM dbo.RoleWiseMenuRights rights
JOIN dbo.AspNetRoles role ON role.Id = rights.RoleId
WHERE rights.SubMenuId = @SubMenuId
  AND role.NormalizedName IN ('ADMIN', 'SUPERADMIN', 'SERVICE', 'SERVICES');

INSERT INTO dbo.RoleWiseMenuRights
    (RoleId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
SELECT role.Id,
       @ParentMenuId,
       @SubMenuId,
       CASE
           WHEN role.NormalizedName IN ('ADMIN', 'SUPERADMIN') THEN 31
           ELSE 3
       END,
       'DealerChallanSetup',
       GETDATE()
FROM dbo.AspNetRoles role
WHERE role.NormalizedName IN ('ADMIN', 'SUPERADMIN', 'SERVICE', 'SERVICES')
  AND NOT EXISTS
  (
      SELECT 1
      FROM dbo.RoleWiseMenuRights existing
      WHERE existing.RoleId = role.Id
        AND existing.SubMenuId = @SubMenuId
  );

COMMIT TRANSACTION;
