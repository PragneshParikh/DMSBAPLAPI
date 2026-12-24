/*
    Dedicated DC Info request and sequential-approval storage.
    Run against the same Identity database used by BAPLdbIdentityContext.
    This does not create SupportTickets records.
*/
IF OBJECT_ID(N'dbo.DcInfoRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DcInfoRequests
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DcInfoRequests PRIMARY KEY,
        RequestNumber nvarchar(40) NOT NULL,
        DealerCode nvarchar(100) NOT NULL,
        DealerName nvarchar(200) NOT NULL,
        ChassisNo nvarchar(100) NOT NULL,
        CustomerName nvarchar(200) NOT NULL,
        CustomerMobile nvarchar(50) NOT NULL,
        SaleDate datetimeoffset(7) NULL,
        VehicleSnapshotJson nvarchar(max) NOT NULL,
        PartGroupId int NOT NULL,
        PartCode nvarchar(100) NOT NULL,
        PartDescription nvarchar(500) NOT NULL,
        Remarks nvarchar(2000) NOT NULL,
        CreatedByUserId nvarchar(450) NOT NULL,
        CreatedByName nvarchar(200) NOT NULL,
        CreatedByDesignation nvarchar(150) NOT NULL,
        Status nvarchar(20) NOT NULL CONSTRAINT DF_DcInfoRequests_Status DEFAULT (N'Pending'),
        CurrentApprovalStep int NOT NULL,
        CurrentApprovalRound int NOT NULL CONSTRAINT DF_DcInfoRequests_CurrentApprovalRound DEFAULT (1),
        CurrentApproverUserId nvarchar(450) NULL,
        CurrentApproverName nvarchar(200) NULL,
        CurrentApproverDesignation nvarchar(150) NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        UpdatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT UQ_DcInfoRequests_RequestNumber UNIQUE (RequestNumber),
        CONSTRAINT CK_DcInfoRequests_Status CHECK (Status IN (N'Pending', N'Approved', N'Rejected', N'Cancelled')),
        CONSTRAINT FK_DcInfoRequests_Creator FOREIGN KEY (CreatedByUserId)
            REFERENCES dbo.AspNetUsers(Id),
        CONSTRAINT FK_DcInfoRequests_CurrentApprover FOREIGN KEY (CurrentApproverUserId)
            REFERENCES dbo.AspNetUsers(Id)
    );
    CREATE INDEX IX_DcInfoRequests_CreatedBy_CreatedAt
        ON dbo.DcInfoRequests (CreatedByUserId, CreatedAt DESC);
    CREATE INDEX IX_DcInfoRequests_CurrentApprover_Status
        ON dbo.DcInfoRequests (CurrentApproverUserId, Status);
END;
GO

IF COL_LENGTH(N'dbo.DcInfoRequests', N'SoldDealerCode') IS NOT NULL
    ALTER TABLE dbo.DcInfoRequests DROP COLUMN SoldDealerCode;
IF COL_LENGTH(N'dbo.DcInfoRequests', N'SoldDealerName') IS NOT NULL
    ALTER TABLE dbo.DcInfoRequests DROP COLUMN SoldDealerName;
GO

IF OBJECT_ID(N'dbo.DcInfoApprovalSteps', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DcInfoApprovalSteps
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DcInfoApprovalSteps PRIMARY KEY,
        RequestId int NOT NULL,
        ApprovalRound int NOT NULL CONSTRAINT DF_DcInfoApprovalSteps_ApprovalRound DEFAULT (1),
        StepOrder int NOT NULL,
        ApproverUserId nvarchar(450) NOT NULL,
        ApproverName nvarchar(200) NOT NULL,
        ApproverDesignation nvarchar(150) NOT NULL,
        Status nvarchar(20) NOT NULL CONSTRAINT DF_DcInfoApprovalSteps_Status DEFAULT (N'Waiting'),
        Remarks nvarchar(2000) NULL,
        DecidedAt datetimeoffset(7) NULL,
        CreatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT UQ_DcInfoApprovalSteps_Request_Round_Step UNIQUE (RequestId, ApprovalRound, StepOrder),
        CONSTRAINT CK_DcInfoApprovalSteps_Status CHECK (Status IN (N'Waiting', N'Pending', N'Approved', N'Rejected', N'Skipped')),
        CONSTRAINT FK_DcInfoApprovalSteps_Request FOREIGN KEY (RequestId)
            REFERENCES dbo.DcInfoRequests(Id) ON DELETE CASCADE,
        CONSTRAINT FK_DcInfoApprovalSteps_Approver FOREIGN KEY (ApproverUserId)
            REFERENCES dbo.AspNetUsers(Id)
    );
    CREATE INDEX IX_DcInfoApprovalSteps_Approver_Status
        ON dbo.DcInfoApprovalSteps (ApproverUserId, Status);
END;
GO
