-- 30.12.2026 Job Prefix holds the prefix only ("JC/288/26-27/"); the job card number is Jobprefix + JobNo everywhere.
-- Job cards saved from 29.12.2026 had the number inside the prefix too ("JC/288/26-27/4" + 4 -> "JC/288/26-27/44").
-- This strips that trailing number. Preview first, then run the UPDATE.
SELECT Id, DealerCode, Jobprefix, JobNo, Jobprefix + CAST(JobNo AS varchar(10)) AS ShownBefore,
       LEFT(Jobprefix, LEN(Jobprefix) - LEN(CAST(JobNo AS varchar(10)))) + CAST(JobNo AS varchar(10)) AS ShownAfter
FROM dbo.JobCardHeader
WHERE CreatedDate >= '2026-12-29' AND JobNo > 0
  AND Jobprefix LIKE '%/' + CAST(JobNo AS varchar(10));

UPDATE dbo.JobCardHeader
SET Jobprefix = LEFT(Jobprefix, LEN(Jobprefix) - LEN(CAST(JobNo AS varchar(10))))
WHERE CreatedDate >= '2026-12-29' AND JobNo > 0
  AND Jobprefix LIKE '%/' + CAST(JobNo AS varchar(10));
PRINT CONCAT('Job prefixes fixed: ', @@ROWCOUNT);
