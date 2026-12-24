IF OBJECT_ID(N'dbo.DcInfoRequests', N'U') IS NULL OR
   OBJECT_ID(N'dbo.DcInfoApprovalSteps', N'U') IS NULL
BEGIN
    ;THROW 50000, 'Create the DC Info request tables before applying this update.', 1;
END;
GO

IF COL_LENGTH(N'dbo.DcInfoRequests', N'CurrentApprovalRound') IS NULL
    ALTER TABLE dbo.DcInfoRequests
        ADD CurrentApprovalRound int NOT NULL
            CONSTRAINT DF_DcInfoRequests_CurrentApprovalRound DEFAULT (1) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoApprovalSteps', N'ApprovalRound') IS NULL
    ALTER TABLE dbo.DcInfoApprovalSteps
        ADD ApprovalRound int NOT NULL
            CONSTRAINT DF_DcInfoApprovalSteps_ApprovalRound DEFAULT (1) WITH VALUES;
GO

IF OBJECT_ID(N'dbo.UQ_DcInfoApprovalSteps_Request_Step', N'UQ') IS NOT NULL
    ALTER TABLE dbo.DcInfoApprovalSteps DROP CONSTRAINT UQ_DcInfoApprovalSteps_Request_Step;
IF OBJECT_ID(N'dbo.UQ_DcInfoApprovalSteps_Request_Round_Step', N'UQ') IS NOT NULL
    ALTER TABLE dbo.DcInfoApprovalSteps DROP CONSTRAINT UQ_DcInfoApprovalSteps_Request_Round_Step;
IF EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DcInfoApprovalSteps')
      AND name IN (
          N'IX_DcInfoApprovalSteps_RequestId_StepOrder',
          N'IX_DcInfoApprovalSteps_RequestId_ApprovalRound_StepOrder'
      )
)
BEGIN
    IF EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.DcInfoApprovalSteps')
          AND name = N'IX_DcInfoApprovalSteps_RequestId_StepOrder'
    )
        DROP INDEX IX_DcInfoApprovalSteps_RequestId_StepOrder ON dbo.DcInfoApprovalSteps;
    IF EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.DcInfoApprovalSteps')
          AND name = N'IX_DcInfoApprovalSteps_RequestId_ApprovalRound_StepOrder'
    )
        DROP INDEX IX_DcInfoApprovalSteps_RequestId_ApprovalRound_StepOrder ON dbo.DcInfoApprovalSteps;
END;
ALTER TABLE dbo.DcInfoApprovalSteps
    ADD CONSTRAINT UQ_DcInfoApprovalSteps_Request_Round_Step
        UNIQUE (RequestId, ApprovalRound, StepOrder);
GO

IF OBJECT_ID(N'dbo.CK_DcInfoRequests_Status', N'C') IS NOT NULL
    ALTER TABLE dbo.DcInfoRequests DROP CONSTRAINT CK_DcInfoRequests_Status;
ALTER TABLE dbo.DcInfoRequests
    ADD CONSTRAINT CK_DcInfoRequests_Status
        CHECK (Status IN (N'Pending', N'Approved', N'Rejected', N'Cancelled'));
GO
