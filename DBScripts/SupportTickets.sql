/*
    Support ticket schema.
    Install manually against the same SQL Server database used by DefaultConnection.
    This script is intentionally not invoked by application startup or migrations.
*/
IF OBJECT_ID(N'dbo.SupportTicketNumberSequences', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketNumberSequences
    (
        DealerCode nvarchar(100) NOT NULL CONSTRAINT PK_SupportTicketNumberSequences PRIMARY KEY,
        NextNumber bigint NOT NULL
    );
END;
GO

IF OBJECT_ID(N'dbo.SupportTickets', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTickets
    (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_SupportTickets PRIMARY KEY,
        TicketNumber nvarchar(120) NOT NULL,
        DealerCode nvarchar(100) NOT NULL,
        DealerName nvarchar(200) NOT NULL,
        DealerContactName nvarchar(150) NOT NULL,
        DealerPhone nvarchar(50) NOT NULL,
        DealerEmail nvarchar(254) NOT NULL,
        ContactPersonName nvarchar(150) NOT NULL CONSTRAINT DF_SupportTickets_ContactPersonName DEFAULT (N''),
        ContactPersonMobile nvarchar(50) NOT NULL CONSTRAINT DF_SupportTickets_ContactPersonMobile DEFAULT (N''),
        LocationCode nvarchar(100) NULL,
        LocationName nvarchar(200) NULL,
        Category nvarchar(40) NOT NULL,
        Subcategory nvarchar(120) NOT NULL,
        TeamName nvarchar(120) NOT NULL,
        Priority nvarchar(20) NOT NULL,
        Remarks nvarchar(max) NOT NULL,
        Status nvarchar(30) NOT NULL CONSTRAINT DF_SupportTickets_Status DEFAULT (N'Open'),
        CreatedByUserId nvarchar(450) NOT NULL,
        AssignedSuperAdminUserId nvarchar(450) NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        UpdatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT UQ_SupportTickets_Dealer_TicketNumber UNIQUE (DealerCode, TicketNumber),
        CONSTRAINT FK_SupportTickets_AssignedSuperAdmin
            FOREIGN KEY (AssignedSuperAdminUserId) REFERENCES dbo.AspNetUsers(Id)
    );
    CREATE INDEX IX_SupportTickets_DealerCode_UpdatedAt
        ON dbo.SupportTickets (DealerCode, UpdatedAt DESC);
    CREATE INDEX IX_SupportTickets_Status_UpdatedAt
        ON dbo.SupportTickets (Status, UpdatedAt DESC);
END;
GO

DECLARE @statusDefaultConstraint sysname;
SELECT @statusDefaultConstraint = defaultConstraint.name
FROM sys.default_constraints defaultConstraint
JOIN sys.columns columnDefinition
    ON columnDefinition.object_id = defaultConstraint.parent_object_id
   AND columnDefinition.column_id = defaultConstraint.parent_column_id
WHERE defaultConstraint.parent_object_id = OBJECT_ID(N'dbo.SupportTickets')
  AND columnDefinition.name = N'Status';

IF @statusDefaultConstraint IS NOT NULL
BEGIN
    DECLARE @dropStatusDefaultSql nvarchar(400);
    SET @dropStatusDefaultSql =
        N'ALTER TABLE dbo.SupportTickets DROP CONSTRAINT ' + QUOTENAME(@statusDefaultConstraint);
    EXEC sys.sp_executesql @dropStatusDefaultSql;
END;

ALTER TABLE dbo.SupportTickets
    ADD CONSTRAINT DF_SupportTickets_Status DEFAULT (N'Open') FOR Status;

UPDATE dbo.SupportTickets SET Status = N'Open' WHERE Status = N'New';
GO

IF COL_LENGTH(N'dbo.SupportTickets', N'ContactPersonName') IS NULL
    ALTER TABLE dbo.SupportTickets
        ADD ContactPersonName nvarchar(150) NOT NULL
            CONSTRAINT DF_SupportTickets_ContactPersonName DEFAULT (N'') WITH VALUES;
GO

IF COL_LENGTH(N'dbo.SupportTickets', N'ContactPersonMobile') IS NULL
    ALTER TABLE dbo.SupportTickets
        ADD ContactPersonMobile nvarchar(50) NOT NULL
            CONSTRAINT DF_SupportTickets_ContactPersonMobile DEFAULT (N'') WITH VALUES;
GO

IF COL_LENGTH(N'dbo.SupportTickets', N'EmailThreadProvider') IS NULL
    ALTER TABLE dbo.SupportTickets ADD EmailThreadProvider nvarchar(20) NULL;
GO

IF COL_LENGTH(N'dbo.SupportTickets', N'EmailThreadRootId') IS NULL
    ALTER TABLE dbo.SupportTickets ADD EmailThreadRootId nvarchar(1000) NULL;
GO

IF COL_LENGTH(N'dbo.SupportTickets', N'EmailThreadLatestId') IS NULL
    ALTER TABLE dbo.SupportTickets ADD EmailThreadLatestId nvarchar(1000) NULL;
GO

IF COL_LENGTH(N'dbo.SupportTickets', N'EmailThreadConversationId') IS NULL
    ALTER TABLE dbo.SupportTickets ADD EmailThreadConversationId nvarchar(1000) NULL;
GO

IF OBJECT_ID(N'dbo.SupportTicketAttachments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketAttachments
    (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_SupportTicketAttachments PRIMARY KEY,
        TicketId uniqueidentifier NOT NULL,
        OriginalFileName nvarchar(255) NOT NULL,
        ContentType nvarchar(150) NOT NULL,
        SizeBytes bigint NOT NULL,
        StorageKey nvarchar(300) NOT NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT FK_SupportTicketAttachments_Ticket
            FOREIGN KEY (TicketId) REFERENCES dbo.SupportTickets(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_SupportTicketAttachments_TicketId ON dbo.SupportTicketAttachments (TicketId);
END;
GO

IF OBJECT_ID(N'dbo.SupportTicketCategories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketCategories
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SupportTicketCategories PRIMARY KEY,
        Name nvarchar(40) NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_SupportTicketCategories_IsActive DEFAULT (1),
        CONSTRAINT UQ_SupportTicketCategories_Name UNIQUE (Name)
    );
END;
GO

IF OBJECT_ID(N'dbo.SupportTicketSubcategories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketSubcategories
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SupportTicketSubcategories PRIMARY KEY,
        CategoryId int NOT NULL,
        Name nvarchar(120) NOT NULL,
        TeamName nvarchar(120) NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_SupportTicketSubcategories_IsActive DEFAULT (1),
        CONSTRAINT UQ_SupportTicketSubcategories_Category_Name UNIQUE (CategoryId, Name),
        CONSTRAINT FK_SupportTicketSubcategories_Category
            FOREIGN KEY (CategoryId) REFERENCES dbo.SupportTicketCategories(Id)
    );
END;
GO

INSERT INTO dbo.SupportTicketCategories (Name, IsActive)
SELECT categories.Name, 1
FROM (VALUES
    (N'Sales'),
    (N'Services'),
    (N'Spares'),
    (N'Training'),
    (N'Repair'),
    (N'Accounts')
) AS categories(Name)
WHERE NOT EXISTS
(
    SELECT 1
    FROM dbo.SupportTicketCategories existing
    WHERE existing.Name = categories.Name
);
GO

INSERT INTO dbo.SupportTicketSubcategories (CategoryId, Name, TeamName, IsActive)
SELECT category.Id, subcategories.Name, subcategories.TeamName, 1
FROM (VALUES
    (N'Sales', N'Process', N'SALES'),
    (N'Sales', N'Job Card', N'SALES'),
    (N'Sales', N'Vehicle Sale Bill', N'SALES'),
    (N'Sales', N'Vehicle Quotation', N'SALES'),
    (N'Sales', N'Vehicle Inward', N'SALES'),
    (N'Sales', N'Lot Inspection', N'SALES'),
    (N'Sales', N'Vehicle Dispatch', N'SALES'),
    (N'Services', N'Estimate', N'SERVICES'),
    (N'Services', N'Job Card', N'SERVICES'),
    (N'Services', N'FFIR', N'SERVICES'),
    (N'Services', N'Repair Bill', N'SERVICES'),
    (N'Services', N'Warranty', N'SERVICES'),
    (N'Services', N'Free Service Claim', N'SERVICES'),
    (N'Services', N'DC Info', N'SERVICES'),
    (N'Spares', N'Parts D2D', N'DMS'),
    (N'Spares', N'Parts Inward', N'DMS'),
    (N'Spares', N'Parts Dispatch', N'DMS'),
    (N'Spares', N'Parts Purchase Order', N'DMS'),
    (N'Spares', N'Item Ledger', N'DMS'),
    (N'Training', N'Sales', N'SALES'),
    (N'Training', N'Services', N'SERVICES'),
    (N'Training', N'Job Card Training', N'SERVICES'),
    (N'Repair', N'Sales', N'SALES'),
    (N'Repair', N'Services', N'SERVICES'),
    (N'Accounts', N'Customer Ledger', N'DMS'),
    (N'Accounts', N'Receipt Entry', N'DMS'),
    (N'Accounts', N'Counter Bill', N'DMS')
) AS subcategories(CategoryName, Name, TeamName)
JOIN dbo.SupportTicketCategories category
    ON category.Name = subcategories.CategoryName
WHERE NOT EXISTS
(
    SELECT 1
    FROM dbo.SupportTicketSubcategories existing
    WHERE existing.CategoryId = category.Id
      AND existing.Name = subcategories.Name
);
GO

IF OBJECT_ID(N'dbo.SupportTicketHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketHistory
    (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SupportTicketHistory PRIMARY KEY,
        TicketId uniqueidentifier NOT NULL,
        EventType nvarchar(40) NOT NULL,
        FromValue nvarchar(500) NULL,
        ToValue nvarchar(500) NULL,
        Note nvarchar(2000) NULL,
        ChangedByUserId nvarchar(450) NOT NULL,
        ChangedByDisplayName nvarchar(200) NOT NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT FK_SupportTicketHistory_Ticket
            FOREIGN KEY (TicketId) REFERENCES dbo.SupportTickets(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_SupportTicketHistory_TicketId_CreatedAt
        ON dbo.SupportTicketHistory (TicketId, CreatedAt);
END;
GO

IF COL_LENGTH(N'dbo.SupportTicketAttachments', N'ActivityHistoryId') IS NULL
BEGIN
    ALTER TABLE dbo.SupportTicketAttachments ADD ActivityHistoryId bigint NULL;
    ALTER TABLE dbo.SupportTicketAttachments
        ADD CONSTRAINT FK_SupportTicketAttachments_History
            FOREIGN KEY (ActivityHistoryId) REFERENCES dbo.SupportTicketHistory(Id);
    CREATE INDEX IX_SupportTicketAttachments_ActivityHistoryId
        ON dbo.SupportTicketAttachments (ActivityHistoryId);
END;
GO

IF OBJECT_ID(N'dbo.SupportTicketReadStates', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketReadStates
    (
        TicketId uniqueidentifier NOT NULL,
        UserId nvarchar(450) NOT NULL,
        LastReadAt datetimeoffset(7) NOT NULL,
        CONSTRAINT PK_SupportTicketReadStates PRIMARY KEY NONCLUSTERED (TicketId, UserId),
        CONSTRAINT FK_SupportTicketReadStates_Ticket
            FOREIGN KEY (TicketId) REFERENCES dbo.SupportTickets(Id) ON DELETE CASCADE
    );
END;
GO

IF EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.SupportTicketReadStates')
      AND name = N'PK_SupportTicketReadStates'
      AND type = 1
)
    ALTER TABLE dbo.SupportTicketReadStates DROP CONSTRAINT PK_SupportTicketReadStates;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.key_constraints
    WHERE parent_object_id = OBJECT_ID(N'dbo.SupportTicketReadStates')
      AND name = N'PK_SupportTicketReadStates'
)
    ALTER TABLE dbo.SupportTicketReadStates
        ADD CONSTRAINT PK_SupportTicketReadStates PRIMARY KEY NONCLUSTERED (TicketId, UserId);
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.SupportTicketReadStates')
      AND name = N'CX_SupportTicketReadStates_TicketId'
)
    CREATE CLUSTERED INDEX CX_SupportTicketReadStates_TicketId
        ON dbo.SupportTicketReadStates (TicketId);
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.SupportTicketReadStates')
      AND name = N'IX_SupportTicketReadStates_UserId_LastReadAt'
)
    CREATE INDEX IX_SupportTicketReadStates_UserId_LastReadAt
        ON dbo.SupportTicketReadStates (UserId, LastReadAt);
GO

IF OBJECT_ID(N'dbo.SupportTicketApprovalRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketApprovalRequests
    (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_SupportTicketApprovalRequests PRIMARY KEY,
        TicketId uniqueidentifier NOT NULL,
        RequestedByUserId nvarchar(450) NOT NULL,
        RequestedByDisplayName nvarchar(200) NOT NULL,
        CurrentApproverUserId nvarchar(450) NOT NULL,
        CurrentLevel int NOT NULL,
        Reason nvarchar(2000) NOT NULL,
        Status nvarchar(20) NOT NULL,
        ResponseNote nvarchar(2000) NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        UpdatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT FK_SupportTicketApprovalRequests_Ticket
            FOREIGN KEY (TicketId) REFERENCES dbo.SupportTickets(Id) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.SupportTicketApprovalRequests')
      AND name = N'UX_SupportTicketApprovalRequests_PendingTicket'
)
    CREATE UNIQUE INDEX UX_SupportTicketApprovalRequests_PendingTicket
        ON dbo.SupportTicketApprovalRequests (TicketId)
        WHERE Status = N'Pending';
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.SupportTicketApprovalRequests')
      AND name = N'IX_SupportTicketApprovalRequests_Approver_Status'
)
    CREATE INDEX IX_SupportTicketApprovalRequests_Approver_Status
        ON dbo.SupportTicketApprovalRequests (CurrentApproverUserId, Status);
GO

IF OBJECT_ID(N'dbo.SupportTicketEmailRoutes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketEmailRoutes
    (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_SupportTicketEmailRoutes PRIMARY KEY,
        Category nvarchar(40) NOT NULL,
        TeamName nvarchar(120) NOT NULL,
        EmailAddress nvarchar(254) NOT NULL,
        IsActive bit NOT NULL,
        UpdatedAt datetimeoffset(7) NOT NULL,
        UpdatedByUserId nvarchar(450) NOT NULL,
        CONSTRAINT UQ_SupportTicketEmailRoutes_Category_Team_Email UNIQUE (Category, TeamName, EmailAddress)
    );
    CREATE INDEX IX_SupportTicketEmailRoutes_Category_IsActive
        ON dbo.SupportTicketEmailRoutes (Category, IsActive);
END;
GO

IF OBJECT_ID(N'dbo.BgEmployeeActingManager', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BgEmployeeActingManager
    (
        EmployeeId int NOT NULL,
        DelegateEmployeeId int NOT NULL,
        EffectiveFrom datetimeoffset(7) NOT NULL,
        EffectiveUntil datetimeoffset(7) NULL,
        CreatedByUserId nvarchar(450) NOT NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        UpdatedByUserId nvarchar(450) NULL,
        UpdatedAt datetimeoffset(7) NULL,
        CONSTRAINT PK_BgEmployeeActingManager PRIMARY KEY (EmployeeId),
        CONSTRAINT CK_BgEmployeeActingManager_Dates CHECK (EffectiveUntil IS NULL OR EffectiveUntil >= EffectiveFrom),
        CONSTRAINT CK_BgEmployeeActingManager_NoSelf CHECK (EmployeeId <> DelegateEmployeeId),
        CONSTRAINT FK_BgEmployeeActingManager_Employee FOREIGN KEY (EmployeeId)
            REFERENCES dbo.BgEmployeeMaster(Id),
        CONSTRAINT FK_BgEmployeeActingManager_Delegate FOREIGN KEY (DelegateEmployeeId)
            REFERENCES dbo.BgEmployeeMaster(Id)
    );
    CREATE INDEX IX_BgEmployeeActingManager_DelegateDates
        ON dbo.BgEmployeeActingManager (DelegateEmployeeId, EffectiveFrom, EffectiveUntil);
END;
GO

IF OBJECT_ID(N'dbo.BgEmployeeMenuRight', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BgEmployeeMenuRight
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_BgEmployeeMenuRight PRIMARY KEY,
        BgEmployeeId int NOT NULL,
        MenuId int NOT NULL,
        SubMenuId int NOT NULL,
        Permission int NOT NULL,
        CreatedBy nvarchar(100) NULL,
        CreatedDate datetime NOT NULL CONSTRAINT DF_BgEmployeeMenuRight_CreatedDate DEFAULT (GETDATE()),
        CONSTRAINT FK_BgEmployeeMenuRight_Employee
            FOREIGN KEY (BgEmployeeId) REFERENCES dbo.BgEmployeeMaster(Id) ON DELETE CASCADE,
        CONSTRAINT UQ_BgEmployeeMenuRight_Employee_SubMenu UNIQUE (BgEmployeeId, SubMenuId)
    );
END;
GO

IF OBJECT_ID(N'dbo.ApplicationPermissionRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ApplicationPermissionRequests
    (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_ApplicationPermissionRequests PRIMARY KEY,
        EmployeeId int NOT NULL,
        RequestedByUserId nvarchar(450) NOT NULL,
        RequestedByDisplayName nvarchar(200) NOT NULL,
        LocationRoleId nvarchar(450) NULL,
        MenuId int NOT NULL,
        SubMenuId int NOT NULL,
        RequestedPermission int NOT NULL,
        PageName nvarchar(200) NOT NULL,
        Reason nvarchar(2000) NOT NULL,
        Status nvarchar(20) NOT NULL CONSTRAINT DF_ApplicationPermissionRequests_Status DEFAULT (N'Pending'),
        CurrentApproverUserId nvarchar(450) NULL,
        CurrentLevel int NOT NULL CONSTRAINT DF_ApplicationPermissionRequests_CurrentLevel DEFAULT (0),
        ResponseNote nvarchar(2000) NULL,
        DecidedByUserId nvarchar(450) NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        UpdatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT CK_ApplicationPermissionRequests_Permission CHECK (RequestedPermission BETWEEN 1 AND 31)
    );
    CREATE INDEX IX_ApplicationPermissionRequests_Employee_Status
        ON dbo.ApplicationPermissionRequests (EmployeeId, Status);
    CREATE INDEX IX_ApplicationPermissionRequests_Approver_Status
        ON dbo.ApplicationPermissionRequests (CurrentApproverUserId, Status);
END;
GO

IF COL_LENGTH(N'dbo.ApplicationPermissionRequests', N'LocationRoleId') IS NULL
    ALTER TABLE dbo.ApplicationPermissionRequests ADD LocationRoleId nvarchar(450) NULL;
GO

IF OBJECT_ID(N'dbo.ApplicationPermissionHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ApplicationPermissionHistory
    (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ApplicationPermissionHistory PRIMARY KEY,
        RequestId uniqueidentifier NOT NULL,
        EventType nvarchar(40) NOT NULL,
        FromValue nvarchar(500) NULL,
        ToValue nvarchar(500) NULL,
        Note nvarchar(2000) NULL,
        ChangedByUserId nvarchar(450) NOT NULL,
        ChangedByDisplayName nvarchar(200) NOT NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT FK_ApplicationPermissionHistory_Request
            FOREIGN KEY (RequestId) REFERENCES dbo.ApplicationPermissionRequests(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_ApplicationPermissionHistory_Request_CreatedAt
        ON dbo.ApplicationPermissionHistory (RequestId, CreatedAt);
END;
GO

IF OBJECT_ID(N'dbo.SupportTicketDealerChallanDetails', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketDealerChallanDetails
    (
        TicketId uniqueidentifier NOT NULL CONSTRAINT PK_SupportTicketDealerChallanDetails PRIMARY KEY,
        SnapshotJson nvarchar(max) NOT NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT FK_SupportTicketDealerChallanDetails_Ticket
            FOREIGN KEY (TicketId) REFERENCES dbo.SupportTickets(Id) ON DELETE CASCADE
    );
END;
GO

IF OBJECT_ID(N'dbo.SupportTicketDealerChallanAccess', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SupportTicketDealerChallanAccess
    (
        TicketId uniqueidentifier NOT NULL,
        UserId nvarchar(450) NOT NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT PK_SupportTicketDealerChallanAccess PRIMARY KEY NONCLUSTERED (TicketId, UserId),
        CONSTRAINT FK_SupportTicketDealerChallanAccess_Ticket
            FOREIGN KEY (TicketId) REFERENCES dbo.SupportTickets(Id) ON DELETE CASCADE
    );
END;
GO

IF EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.SupportTicketDealerChallanAccess')
      AND name = N'PK_SupportTicketDealerChallanAccess'
      AND type = 1
)
    ALTER TABLE dbo.SupportTicketDealerChallanAccess
        DROP CONSTRAINT PK_SupportTicketDealerChallanAccess;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.key_constraints
    WHERE parent_object_id = OBJECT_ID(N'dbo.SupportTicketDealerChallanAccess')
      AND name = N'PK_SupportTicketDealerChallanAccess'
)
    ALTER TABLE dbo.SupportTicketDealerChallanAccess
        ADD CONSTRAINT PK_SupportTicketDealerChallanAccess
            PRIMARY KEY NONCLUSTERED (TicketId, UserId);
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.SupportTicketDealerChallanAccess')
      AND name = N'CX_SupportTicketDealerChallanAccess_TicketId'
)
    CREATE CLUSTERED INDEX CX_SupportTicketDealerChallanAccess_TicketId
        ON dbo.SupportTicketDealerChallanAccess (TicketId);
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.SupportTicketDealerChallanAccess')
      AND name = N'IX_SupportTicketDealerChallanAccess_UserId'
)
    CREATE INDEX IX_SupportTicketDealerChallanAccess_UserId
        ON dbo.SupportTicketDealerChallanAccess (UserId);
GO
