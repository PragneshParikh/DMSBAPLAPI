SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.BgDesignationMenuRight', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BgDesignationMenuRight
    (
        Id             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_BgDesignationMenuRight PRIMARY KEY,
        DesignationId  INT NOT NULL,
        MenuId         INT NOT NULL,
        SubMenuId      INT NOT NULL,
        Permission     INT NOT NULL,
        CreatedBy      NVARCHAR(100) NULL,
        CreatedDate    DATETIME NOT NULL CONSTRAINT DF_BgDesignationMenuRight_CreatedDate DEFAULT (GETDATE()),
        CONSTRAINT FK_BgDesignationMenuRight_Designation
            FOREIGN KEY (DesignationId) REFERENCES dbo.DesignationMaster (DesignationId) ON DELETE CASCADE,
        CONSTRAINT UQ_BgDesignationMenuRight_Designation_SubMenu
            UNIQUE (DesignationId, SubMenuId)
    );
END;
GO
