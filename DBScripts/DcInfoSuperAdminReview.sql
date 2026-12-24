/*
    Adds DC Info part lines, private SuperAdmin review notes, and action history.
    Run against the Identity database used by BAPLdbIdentityContext before deploying
    the matching API and Angular changes.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.DcInfoRequests', N'AssignedSuperAdminUserId') IS NULL
    ALTER TABLE dbo.DcInfoRequests ADD AssignedSuperAdminUserId nvarchar(450) NULL;
IF COL_LENGTH(N'dbo.DcInfoRequests', N'SuperAdminRemarks') IS NULL
    ALTER TABLE dbo.DcInfoRequests ADD SuperAdminRemarks nvarchar(2000) NULL;
IF COL_LENGTH(N'dbo.DcInfoRequests', N'AssignedSuperAdminName') IS NULL
    ALTER TABLE dbo.DcInfoRequests ADD AssignedSuperAdminName nvarchar(200) NULL;

IF NOT EXISTS
(
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_DcInfoRequests_AssignedSuperAdmin'
)
    ALTER TABLE dbo.DcInfoRequests WITH CHECK
        ADD CONSTRAINT FK_DcInfoRequests_AssignedSuperAdmin
        FOREIGN KEY (AssignedSuperAdminUserId) REFERENCES dbo.AspNetUsers(Id);

IF OBJECT_ID(N'dbo.CK_DcInfoRequests_Status', N'C') IS NOT NULL
    ALTER TABLE dbo.DcInfoRequests DROP CONSTRAINT CK_DcInfoRequests_Status;
ALTER TABLE dbo.DcInfoRequests WITH CHECK
    ADD CONSTRAINT CK_DcInfoRequests_Status
    CHECK (Status IN (N'PendingSuperAdmin', N'Pending', N'Approved', N'Rejected', N'Cancelled'));

UPDATE step
SET Status = CASE
    WHEN UPPER(REPLACE(step.ApproverDesignation, N' ', N'')) LIKE N'%GENERALMANAGER%'
         AND UPPER(REPLACE(step.ApproverDesignation, N' ', N'')) NOT LIKE N'%ASSISTANT%'
         AND UPPER(REPLACE(step.ApproverDesignation, N' ', N'')) NOT LIKE N'%DEPUTY%'
        THEN N'Pending'
    ELSE N'Skipped'
END
FROM dbo.DcInfoApprovalSteps step
JOIN dbo.DcInfoRequests request ON request.Id = step.RequestId
WHERE request.Status = N'Pending'
  AND step.ApprovalRound = request.CurrentApprovalRound
  AND step.Status IN (N'Pending', N'Waiting');

UPDATE request
SET CurrentApprovalStep = step.StepOrder,
    CurrentApproverUserId = step.ApproverUserId,
    CurrentApproverName = step.ApproverName,
    CurrentApproverDesignation = step.ApproverDesignation
FROM dbo.DcInfoRequests request
JOIN dbo.DcInfoApprovalSteps step
    ON step.RequestId = request.Id
   AND step.ApprovalRound = request.CurrentApprovalRound
   AND step.Status = N'Pending'
WHERE request.Status = N'Pending'
  AND UPPER(REPLACE(step.ApproverDesignation, N' ', N'')) LIKE N'%GENERALMANAGER%'
  AND UPPER(REPLACE(step.ApproverDesignation, N' ', N'')) NOT LIKE N'%ASSISTANT%'
  AND UPPER(REPLACE(step.ApproverDesignation, N' ', N'')) NOT LIKE N'%DEPUTY%';

IF OBJECT_ID(N'dbo.DcInfoRequestParts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DcInfoRequestParts
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DcInfoRequestParts PRIMARY KEY,
        RequestId int NOT NULL,
        PartGroupId int NOT NULL,
        PartCode nvarchar(100) NOT NULL,
        PartDescription nvarchar(500) NOT NULL,
        CONSTRAINT FK_DcInfoRequestParts_Request FOREIGN KEY (RequestId)
            REFERENCES dbo.DcInfoRequests(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_DcInfoRequestParts_RequestId
        ON dbo.DcInfoRequestParts (RequestId);
END;

INSERT INTO dbo.DcInfoRequestParts (RequestId, PartGroupId, PartCode, PartDescription)
SELECT request.Id, request.PartGroupId, request.PartCode, request.PartDescription
FROM dbo.DcInfoRequests request
WHERE NOT EXISTS
(
    SELECT 1 FROM dbo.DcInfoRequestParts part WHERE part.RequestId = request.Id
);

IF OBJECT_ID(N'dbo.DcInfoRequestHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DcInfoRequestHistory
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DcInfoRequestHistory PRIMARY KEY,
        RequestId int NOT NULL,
        PartId int NULL,
        Action nvarchar(50) NOT NULL,
        PartCode nvarchar(100) NULL,
        PreviousValue nvarchar(max) NULL,
        NewValue nvarchar(max) NULL,
        Remarks nvarchar(2000) NULL,
        ActorUserId nvarchar(450) NOT NULL,
        ActorName nvarchar(200) NOT NULL,
        IsPrivate bit NOT NULL CONSTRAINT DF_DcInfoRequestHistory_IsPrivate DEFAULT (0),
        CreatedAt datetimeoffset(7) NOT NULL,
        CONSTRAINT FK_DcInfoRequestHistory_Request FOREIGN KEY (RequestId)
            REFERENCES dbo.DcInfoRequests(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_DcInfoRequestHistory_Request_CreatedAt
        ON dbo.DcInfoRequestHistory (RequestId, CreatedAt);
END;

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DcInfoRequests')
      AND name = N'IX_DcInfoRequests_AssignedSuperAdmin_Status'
)
    CREATE INDEX IX_DcInfoRequests_AssignedSuperAdmin_Status
        ON dbo.DcInfoRequests (AssignedSuperAdminUserId, Status);

COMMIT TRANSACTION;
