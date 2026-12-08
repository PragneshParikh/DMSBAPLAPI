-- Run against the SQL Server hosting JobCardScanner before deploying the API changes.
USE [JobCardScanner];
GO

SELECT DB_NAME() AS CurrentDatabase;
GO

IF OBJECT_ID('dbo.JobCards', 'U') IS NULL
    THROW 50001, 'dbo.JobCards was not found. Select the JobCardScanner database before running this script.', 1;
GO

IF COL_LENGTH('dbo.JobCards', 'CreatedFrom') IS NULL
    ALTER TABLE dbo.JobCards ADD CreatedFrom nvarchar(10) NULL;
GO

UPDATE dbo.JobCards
SET CreatedFrom = CASE WHEN UPPER(LTRIM(RTRIM(CreatedFrom))) = 'APP' THEN 'App' ELSE 'Portal' END
WHERE CreatedFrom IS NULL
   OR LTRIM(RTRIM(CreatedFrom)) COLLATE Latin1_General_100_BIN2 NOT IN ('App', 'Portal');
GO

IF EXISTS
(
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID('dbo.JobCards')
      AND name = 'CreatedFrom'
      AND is_nullable = 1
)
    ALTER TABLE dbo.JobCards ALTER COLUMN CreatedFrom nvarchar(10) NOT NULL;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.default_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.JobCards')
      AND name = 'DF_JobCards_CreatedFrom'
)
    ALTER TABLE dbo.JobCards
        ADD CONSTRAINT DF_JobCards_CreatedFrom DEFAULT ('Portal') FOR CreatedFrom;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.JobCards')
      AND name = 'CK_JobCards_CreatedFrom'
)
    ALTER TABLE dbo.JobCards WITH CHECK
        ADD CONSTRAINT CK_JobCards_CreatedFrom CHECK (CreatedFrom IN ('App', 'Portal'));
GO
