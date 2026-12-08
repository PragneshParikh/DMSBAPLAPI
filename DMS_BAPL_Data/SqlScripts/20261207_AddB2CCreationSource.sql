-- Run against the DMS SQL Server before deploying the API changes.
USE [BAPLDMSvad];
GO

SELECT DB_NAME() AS CurrentDatabase;
GO

IF OBJECT_ID('dbo.JobCardHeader', 'U') IS NULL
    THROW 50001, 'dbo.JobCardHeader was not found. Select the DMS database before running this script.', 1;
GO

IF COL_LENGTH('dbo.JobCardHeader', 'CreationSource') IS NULL
    ALTER TABLE dbo.JobCardHeader ADD CreationSource nvarchar(10) NULL;
GO

UPDATE dbo.JobCardHeader
SET CreationSource = CASE WHEN UPPER(LTRIM(RTRIM(CreationSource))) = 'APP' THEN 'App' ELSE 'Portal' END
WHERE CreationSource IS NULL
   OR LTRIM(RTRIM(CreationSource)) COLLATE Latin1_General_100_BIN2 NOT IN ('App', 'Portal');
GO

IF EXISTS
(
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID('dbo.JobCardHeader')
      AND name = 'CreationSource'
      AND is_nullable = 1
)
    ALTER TABLE dbo.JobCardHeader ALTER COLUMN CreationSource nvarchar(10) NOT NULL;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.default_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.JobCardHeader')
      AND name = 'DF_JobCardHeader_CreationSource'
)
    ALTER TABLE dbo.JobCardHeader
        ADD CONSTRAINT DF_JobCardHeader_CreationSource DEFAULT ('Portal') FOR CreationSource;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.JobCardHeader')
      AND name = 'CK_JobCardHeader_CreationSource'
)
    ALTER TABLE dbo.JobCardHeader WITH CHECK
        ADD CONSTRAINT CK_JobCardHeader_CreationSource CHECK (CreationSource IN ('App', 'Portal'));
GO
