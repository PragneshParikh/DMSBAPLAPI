-- 30.12.2026 B2B job card Priority (B2B Priority Master). RUN BEFORE STARTING THE NEW API BUILD.
IF COL_LENGTH('dbo.JobCardHeader', 'Priority') IS NULL
    ALTER TABLE dbo.JobCardHeader ADD Priority int NULL;   -- = dbo.B2BPriorityMaster.Id
GO
SELECT COL_LENGTH('dbo.JobCardHeader', 'Priority') AS PriorityColumnBytes;   -- 4 = added
