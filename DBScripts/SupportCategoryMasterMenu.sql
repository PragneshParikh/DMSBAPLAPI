/*
    Registers Support Category Master under the existing Masters menu.
    Run against the DMS database used by BapldmsvadContext.
    Menu id 187 is used by app.routes.ts.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @MenuId int = 187;
DECLARE @MenuPath nvarchar(200) = '/masters/support-category-master';
DECLARE @MastersMenuId int;
DECLARE @MastersRootCount int;
DECLARE @SerialNo int;

SELECT @MastersRootCount = COUNT(*), @MastersMenuId = MIN(Id)
FROM dbo.MenuMaster
WHERE ParentMenuId IS NULL
  AND LOWER(MenuName) IN ('master', 'masters');

IF @MastersRootCount <> 1
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50021, 'Expected exactly one top-level Master/Masters menu; resolve the menu tree before running this script.', 1;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE Id = @MenuId
      AND (ISNULL(ParentMenuId, -1) <> @MastersMenuId OR ISNULL(PathName, '') <> @MenuPath)
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50022, 'MenuMaster id 187 is already assigned to another page; update app.routes.ts and this script together.', 1;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE PathName = @MenuPath
      AND Id <> @MenuId
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50023, 'Support Category Master path is already assigned to another menu id.', 1;
END;

IF NOT EXISTS (SELECT 1 FROM dbo.MenuMaster WHERE Id = @MenuId)
BEGIN
    SELECT @SerialNo = ISNULL(MAX(SerialNo), 0) + 1
    FROM dbo.MenuMaster
    WHERE ParentMenuId = @MastersMenuId;

    SET IDENTITY_INSERT dbo.MenuMaster ON;
    INSERT INTO dbo.MenuMaster
        (Id, MenuName, ParentMenuId, PathName, SerialNo, ModuleName, CreatedBy, CreatedDate)
    VALUES
        (@MenuId, 'Support Category Master', @MastersMenuId, @MenuPath, @SerialNo, 'showroom', 'SupportCategoryMenuSetup', GETDATE());
    SET IDENTITY_INSERT dbo.MenuMaster OFF;
END
ELSE
BEGIN
    UPDATE dbo.MenuMaster
    SET MenuName = 'Support Category Master',
        ParentMenuId = @MastersMenuId,
        PathName = @MenuPath,
        ModuleName = 'showroom',
        UpdatedBy = 'SupportCategoryMenuSetup',
        UpdatedDate = GETDATE()
    WHERE Id = @MenuId;
END;

UPDATE rights
SET Permission = ISNULL(rights.Permission, 0) | 1,
    MenuId = @MastersMenuId,
    UpdatedBy = 'SupportCategoryMenuSetup',
    UpdatedDate = GETDATE()
FROM dbo.RoleWiseMenuRights rights
JOIN dbo.AspNetRoles role ON role.Id = rights.RoleId
WHERE rights.SubMenuId = @MenuId
  AND LOWER(role.Name) IN ('admin', 'superadmin');

INSERT INTO dbo.RoleWiseMenuRights
    (RoleId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
SELECT role.Id, @MastersMenuId, @MenuId, 1, 'SupportCategoryMenuSetup', GETDATE()
FROM dbo.AspNetRoles role
WHERE LOWER(role.Name) IN ('admin', 'superadmin')
  AND NOT EXISTS
  (
      SELECT 1
      FROM dbo.RoleWiseMenuRights existing
      WHERE existing.RoleId = role.Id
        AND existing.SubMenuId = @MenuId
  );

COMMIT TRANSACTION;
