-- Stores the DMS Estimate associated with a B2B JobCardScanner job card.
-- Run against the DMS database before deploying the API changes.
SELECT DB_NAME() AS CurrentDatabase;
GO

IF OBJECT_ID('dbo.EstimateHeader', 'U') IS NULL
    THROW 50001, 'dbo.EstimateHeader was not found. Select the DMS database before running this script.', 1;
GO

IF OBJECT_ID('dbo.B2BJobCardEstimateLink', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.B2BJobCardEstimateLink
    (
        Id int IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_B2BJobCardEstimateLink PRIMARY KEY,
        B2BJobCardId uniqueidentifier NOT NULL,
        EstimateId int NOT NULL,
        EstimationNo nvarchar(50) NOT NULL,
        DealerCode nvarchar(30) NOT NULL,
        CreatedAt datetime2 NOT NULL
            CONSTRAINT DF_B2BJobCardEstimateLink_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_B2BJobCardEstimateLink_EstimateHeader
            FOREIGN KEY (EstimateId) REFERENCES dbo.EstimateHeader (Id)
    );
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.B2BJobCardEstimateLink')
      AND name = 'UX_B2BJobCardEstimateLink_B2BJobCardId'
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX UX_B2BJobCardEstimateLink_B2BJobCardId
        ON dbo.B2BJobCardEstimateLink (B2BJobCardId);
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.B2BJobCardEstimateLink')
      AND name = 'IX_B2BJobCardEstimateLink_EstimateId'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_B2BJobCardEstimateLink_EstimateId
        ON dbo.B2BJobCardEstimateLink (EstimateId);
END;
GO
