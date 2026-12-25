-- 25.12.2026  DMS database (BAPLDMSvad) - Employee Rights (dealer employees, EmployeeMaster / Location Login)
-- RUN ONCE, before deploying. Creates the rights table and the menu entry "Dealer Employee Rights" (/employee-rights).
SET NOCOUNT ON;

IF OBJECT_ID('dbo.DealerEmployeeMenuRight', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.DealerEmployeeMenuRight
    (
        Id          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DealerEmployeeMenuRight PRIMARY KEY,
        EmployeeId  int           NOT NULL,      -- dbo.EmployeeMaster.Id
        MenuId      int           NOT NULL,      -- parent menu (MenuMaster.ParentMenuId)
        SubMenuId   int           NOT NULL,      -- page (MenuMaster.Id)
        Permission  int           NOT NULL,      -- same bits as RoleWiseMenuRights (View 1, Add 2, Edit 4, Delete 8, Print 16, Export 32 ...)
        CreatedBy   nvarchar(450) NOT NULL,
        CreatedDate datetime      NOT NULL CONSTRAINT DF_DealerEmployeeMenuRight_CreatedDate DEFAULT (GETDATE()),
        CONSTRAINT FK_DealerEmployeeMenuRight_Employee FOREIGN KEY (EmployeeId) REFERENCES dbo.EmployeeMaster (Id) ON DELETE CASCADE,
        CONSTRAINT UQ_DealerEmployeeMenuRight UNIQUE (EmployeeId, SubMenuId)
    );
    PRINT 'Table dbo.DealerEmployeeMenuRight created.';
END
ELSE PRINT 'Table dbo.DealerEmployeeMenuRight already exists.';

-- menu entry under WorkShop > Master (MenuMaster Id 1); move it later in Role Menu Rights > Menus & Pages if wanted
IF NOT EXISTS (SELECT 1 FROM dbo.MenuMaster WHERE PathName = '/employee-rights')
BEGIN
    INSERT dbo.MenuMaster (MenuName, ParentMenuId, PathName, SerialNo, ModuleName, CreatedBy, CreatedDate)
    VALUES (N'Dealer Employee Rights', 1, N'/employee-rights', 37, N'workshop', N'rights-upgrade-25.12.2026', GETDATE());
    PRINT CONCAT('Menu "Dealer Employee Rights" added, Id = ', SCOPE_IDENTITY());
END

-- the Dealer role must have this page to see it: tick "Dealer Employee Rights" (View) for the Dealer role in /role-menu-rights,
-- or run this (Dealer role, View only):
-- INSERT dbo.RoleWiseMenuRights (RoleId, MenuId, SubMenuId, Permission, CreatedBy, CreatedDate)
-- SELECT r.Id, 1, m.Id, 1, N'rights-upgrade-25.12.2026', GETDATE()
-- FROM dbo.AspNetRoles r CROSS JOIN dbo.MenuMaster m
-- WHERE r.Name = N'Dealer' AND m.PathName = N'/employee-rights'
--   AND NOT EXISTS (SELECT 1 FROM dbo.RoleWiseMenuRights w WHERE w.RoleId = r.Id AND w.SubMenuId = m.Id);

-- 25.12.2026 rename (for databases where the menu was already added as 'Employee Rights')
UPDATE dbo.MenuMaster SET MenuName = N'Dealer Employee Rights' WHERE PathName = '/employee-rights' AND MenuName <> N'Dealer Employee Rights';
PRINT CONCAT('Renamed rows: ', @@ROWCOUNT);
