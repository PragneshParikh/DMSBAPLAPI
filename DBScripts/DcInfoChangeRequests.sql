/*
    Makes initial DC Info SuperAdmin assignment optional and adds the
    post-creation TSM change/delete request workflow.
    Run against the Identity database used by BAPLdbIdentityContext.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.DcInfoRequests', N'U') IS NULL
    THROW 50000, 'Create the DC Info request tables before applying this update.', 1;

IF COL_LENGTH(N'dbo.DcInfoRequests', N'AssignedSuperAdminUserId') IS NULL
    ALTER TABLE dbo.DcInfoRequests ADD AssignedSuperAdminUserId nvarchar(450) NULL;
ELSE
    ALTER TABLE dbo.DcInfoRequests ALTER COLUMN AssignedSuperAdminUserId nvarchar(450) NULL;

IF COL_LENGTH(N'dbo.DcInfoRequests', N'AssignedSuperAdminName') IS NULL
    ALTER TABLE dbo.DcInfoRequests ADD AssignedSuperAdminName nvarchar(200) NULL;
ELSE
    ALTER TABLE dbo.DcInfoRequests ALTER COLUMN AssignedSuperAdminName nvarchar(200) NULL;

IF COL_LENGTH(N'dbo.DcInfoRequests', N'SuperAdminRemarks') IS NULL
    ALTER TABLE dbo.DcInfoRequests ADD SuperAdminRemarks nvarchar(2000) NULL;

IF OBJECT_ID(N'dbo.DcInfoChangeRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DcInfoChangeRequests
    (
        Id int IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_DcInfoChangeRequests PRIMARY KEY,
        RequestId int NOT NULL,
        Scope nvarchar(10) NOT NULL,
        PartId int NULL,
        PartCode nvarchar(100) NULL,
        Action nvarchar(10) NOT NULL,
        Status nvarchar(20) NOT NULL
            CONSTRAINT DF_DcInfoChangeRequests_Status DEFAULT (N'Pending'),
        Reason nvarchar(2000) NOT NULL,
        RequestedByUserId nvarchar(450) NOT NULL,
        RequestedByName nvarchar(200) NOT NULL,
        RequestedByEmployeeCode nvarchar(100) NULL,
        RequestedByDesignation nvarchar(150) NOT NULL,
        AssignedSuperAdminUserId nvarchar(450) NOT NULL,
        AssignedSuperAdminName nvarchar(200) NOT NULL,
        ReviewedByUserId nvarchar(450) NULL,
        ReviewedByName nvarchar(200) NULL,
        ReviewRemarks nvarchar(2000) NULL,
        RequestedAt datetimeoffset(7) NOT NULL,
        ReviewedAt datetimeoffset(7) NULL,
        CONSTRAINT CK_DcInfoChangeRequests_Scope
            CHECK (Scope IN (N'Record', N'Part')),
        CONSTRAINT CK_DcInfoChangeRequests_Action
            CHECK (Action IN (N'Edit', N'Delete')),
        CONSTRAINT CK_DcInfoChangeRequests_Status
            CHECK (Status IN (N'Pending', N'Approved', N'Rejected')),
        CONSTRAINT CK_DcInfoChangeRequests_Target
            CHECK ((Scope = N'Record' AND PartId IS NULL) OR
                   (Scope = N'Part' AND PartId IS NOT NULL)),
        CONSTRAINT FK_DcInfoChangeRequests_Request
            FOREIGN KEY (RequestId) REFERENCES dbo.DcInfoRequests(Id) ON DELETE CASCADE,
        CONSTRAINT FK_DcInfoChangeRequests_Requester
            FOREIGN KEY (RequestedByUserId) REFERENCES dbo.AspNetUsers(Id),
        CONSTRAINT FK_DcInfoChangeRequests_AssignedSuperAdmin
            FOREIGN KEY (AssignedSuperAdminUserId) REFERENCES dbo.AspNetUsers(Id),
        CONSTRAINT FK_DcInfoChangeRequests_Reviewer
            FOREIGN KEY (ReviewedByUserId) REFERENCES dbo.AspNetUsers(Id)
    );
END;

IF COL_LENGTH(N'dbo.DcInfoChangeRequests', N'RequestedByEmployeeCode') IS NULL
    ALTER TABLE dbo.DcInfoChangeRequests ADD RequestedByEmployeeCode nvarchar(100) NULL;

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DcInfoChangeRequests')
      AND name = N'IX_DcInfoChangeRequests_Assigned_Status'
)
    CREATE INDEX IX_DcInfoChangeRequests_Assigned_Status
        ON dbo.DcInfoChangeRequests (AssignedSuperAdminUserId, Status, RequestedAt);

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DcInfoChangeRequests')
      AND name = N'IX_DcInfoChangeRequests_Request_Status_Scope_Part'
)
    CREATE INDEX IX_DcInfoChangeRequests_Request_Status_Scope_Part
        ON dbo.DcInfoChangeRequests (RequestId, Status, Scope, PartId);

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DcInfoChangeRequests')
      AND name = N'UX_DcInfoChangeRequests_PendingRecord'
)
    CREATE UNIQUE INDEX UX_DcInfoChangeRequests_PendingRecord
        ON dbo.DcInfoChangeRequests (RequestId)
        WHERE Scope = N'Record' AND Status = N'Pending';

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DcInfoChangeRequests')
      AND name = N'UX_DcInfoChangeRequests_PendingPart'
)
    CREATE UNIQUE INDEX UX_DcInfoChangeRequests_PendingPart
        ON dbo.DcInfoChangeRequests (RequestId, PartId)
        WHERE Scope = N'Part' AND Status = N'Pending';

COMMIT TRANSACTION;
