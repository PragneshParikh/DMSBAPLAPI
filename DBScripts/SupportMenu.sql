/*
    Creates the Support menu section and its Tickets page.
    Run against the DMS database used by BapldmsvadContext.
    Menu ids 185 (Support group) and 186 (Tickets page) are reserved by the
    application. The script stops if either id or the route is already used.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @SupportMenuId int = 185;
DECLARE @TicketsMenuId int = 186;
DECLARE @SupportSerialNo int;
DECLARE @TicketsSerialNo int;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE Id = @SupportMenuId
      AND (ParentMenuId IS NOT NULL OR MenuName <> 'Support' OR LOWER(ISNULL(ModuleName, '')) <> 'support')
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50011, 'MenuMaster id 185 is already assigned to another menu; resolve the id conflict before running this script.', 1;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE ParentMenuId IS NULL
      AND MenuName = 'Support'
      AND LOWER(ISNULL(ModuleName, '')) = 'support'
      AND Id <> @SupportMenuId
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50014, 'A Support menu already exists under a different id; update app.routes.ts and this script together.', 1;
END;

IF NOT EXISTS (SELECT 1 FROM dbo.MenuMaster WHERE Id = @SupportMenuId)
BEGIN
    SELECT @SupportSerialNo = ISNULL(MAX(SerialNo), 0) + 1
    FROM dbo.MenuMaster
    WHERE ParentMenuId IS NULL;

    SET IDENTITY_INSERT dbo.MenuMaster ON;
    INSERT INTO dbo.MenuMaster
        (Id, MenuName, ParentMenuId, PathName, SerialNo, ModuleName, CreatedBy, CreatedDate)
    VALUES
        (@SupportMenuId, 'Support', NULL, NULL, @SupportSerialNo, 'support', 'SupportMenuSetup', GETDATE());
    SET IDENTITY_INSERT dbo.MenuMaster OFF;
END
ELSE
BEGIN
    UPDATE dbo.MenuMaster
    SET MenuName = 'Support',
        ParentMenuId = NULL,
        PathName = NULL,
        ModuleName = 'support',
        UpdatedBy = 'SupportMenuSetup',
        UpdatedDate = GETDATE()
    WHERE Id = @SupportMenuId;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE Id = @TicketsMenuId
      AND (PathName IS NULL OR PathName <> '/support/tickets')
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50012, 'MenuMaster id 186 is already assigned to another page; update app.routes.ts and this script together.', 1;
END;

IF EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE PathName = '/support/tickets'
      AND Id <> @TicketsMenuId
)
BEGIN
    ROLLBACK TRANSACTION;
    ;THROW 50013, 'A Tickets menu row already exists under a different id; update app.routes.ts to that id.', 1;
END;

IF NOT EXISTS (SELECT 1 FROM dbo.MenuMaster WHERE Id = @TicketsMenuId)
BEGIN
    SELECT @TicketsSerialNo = ISNULL(MAX(SerialNo), 0) + 1
    FROM dbo.MenuMaster
    WHERE ParentMenuId = @SupportMenuId;

    SET IDENTITY_INSERT dbo.MenuMaster ON;
    INSERT INTO dbo.MenuMaster
        (Id, MenuName, ParentMenuId, PathName, SerialNo, ModuleName, CreatedBy, CreatedDate)
    VALUES
        (@TicketsMenuId, 'Tickets', @SupportMenuId, '/support/tickets', @TicketsSerialNo, 'support', 'SupportMenuSetup', GETDATE());
    SET IDENTITY_INSERT dbo.MenuMaster OFF;
END
ELSE
BEGIN
    UPDATE dbo.MenuMaster
    SET MenuName = 'Tickets',
        ParentMenuId = @SupportMenuId,
        PathName = '/support/tickets',
        ModuleName = 'support',
        UpdatedBy = 'SupportMenuSetup',
        UpdatedDate = GETDATE()
    WHERE Id = @TicketsMenuId;
END;

INSERT INTO dbo.RoleWiseMenuRights
    (RoleId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
SELECT role.Id, @SupportMenuId, @TicketsMenuId, 1, 'SupportMenuSetup', GETDATE()
FROM dbo.AspNetRoles role
WHERE NOT EXISTS
(
    SELECT 1
    FROM dbo.RoleWiseMenuRights existing
    WHERE existing.RoleId = role.Id
      AND existing.SubMenuId = @TicketsMenuId
);

COMMIT TRANSACTION;
