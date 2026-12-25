SET XACT_ABORT ON;

IF COL_LENGTH(N'dbo.DesignationMaster', N'ApplicableTo') IS NULL
BEGIN
    ALTER TABLE dbo.DesignationMaster
        ADD ApplicableTo nvarchar(20) NULL;
END;
GO

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    UPDATE designation
    SET ApplicableTo =
        CASE
            WHEN normalized.Name IN
                 (N'captain', N'vicecaptain', N'supervisor', N'salesexecutive',
                  N'salesexecutives', N'serviceengineer')
                 AND EXISTS
                 (
                     SELECT 1
                     FROM dbo.BgEmployeeMaster bgEmployee
                     WHERE bgEmployee.DesignationId = designation.DesignationId
                 )
                THEN N'Both'
            WHEN normalized.Name IN
                 (N'captain', N'vicecaptain', N'supervisor', N'salesexecutive',
                  N'salesexecutives', N'serviceengineer')
                THEN N'DealerEmployee'
            WHEN EXISTS
                 (
                     SELECT 1
                     FROM dbo.BgEmployeeMaster bgEmployee
                     WHERE bgEmployee.DesignationId = designation.DesignationId
                 )
                 AND EXISTS
                 (
                     SELECT 1
                     FROM dbo.EmployeeMaster dealerEmployee
                     WHERE TRY_CONVERT(int, dealerEmployee.Designation) = designation.DesignationId
                 )
                THEN N'Both'
            WHEN EXISTS
                 (
                     SELECT 1
                     FROM dbo.EmployeeMaster dealerEmployee
                     WHERE TRY_CONVERT(int, dealerEmployee.Designation) = designation.DesignationId
                 )
                THEN N'DealerEmployee'
            ELSE N'BGEmployee'
        END
    FROM dbo.DesignationMaster designation
    CROSS APPLY
    (
        SELECT LOWER(
            REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                LTRIM(RTRIM(designation.DesignationName)),
                N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N'')
        ) AS Name
    ) normalized
    WHERE designation.ApplicableTo IS NULL;

    UPDATE dbo.DesignationMaster
    SET ApplicableTo = N'BGEmployee'
    WHERE ApplicableTo NOT IN (N'BGEmployee', N'DealerEmployee', N'Both');

    IF NOT EXISTS
    (
        SELECT 1
        FROM sys.default_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.DesignationMaster')
          AND name = N'DF_DesignationMaster_ApplicableTo'
    )
    BEGIN
        ALTER TABLE dbo.DesignationMaster
            ADD CONSTRAINT DF_DesignationMaster_ApplicableTo
            DEFAULT (N'BGEmployee') FOR ApplicableTo;
    END;

    ALTER TABLE dbo.DesignationMaster
        ALTER COLUMN ApplicableTo nvarchar(20) NOT NULL;

    IF NOT EXISTS
    (
        SELECT 1
        FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.DesignationMaster')
          AND name = N'CK_DesignationMaster_ApplicableTo'
    )
    BEGIN
        ALTER TABLE dbo.DesignationMaster WITH CHECK
            ADD CONSTRAINT CK_DesignationMaster_ApplicableTo
            CHECK (ApplicableTo IN (N'BGEmployee', N'DealerEmployee', N'Both'));
    END;

    DECLARE @DealerDesignations TABLE
    (
        DesignationName nvarchar(150) NOT NULL,
        Abbreviation nvarchar(50) NOT NULL,
        NormalizedName nvarchar(30) NOT NULL
    );

    INSERT INTO @DealerDesignations (DesignationName, Abbreviation, NormalizedName)
    VALUES
        (N'Captain', N'DLR-CAPTAIN', N'captain'),
        (N'Vice Captain', N'DLR-VICE-CAPTAIN', N'vicecaptain'),
        (N'Supervisor', N'DLR-SUPERVISOR', N'supervisor'),
        (N'Sales Executive', N'DLR-SALES-EXEC', N'salesexecutive'),
        (N'Service Engineer', N'DLR-SERVICE-ENG', N'serviceengineer');

    INSERT INTO dbo.DesignationMaster
        (Abbreviation, DesignationName, DepartmentId, ApplicableTo, IsActive, CreatedBy, CreatedDate)
    SELECT
        CASE
            WHEN EXISTS
            (
                SELECT 1
                FROM dbo.DesignationMaster existing
                WHERE existing.Abbreviation = desired.Abbreviation
            )
                THEN CONCAT(desired.Abbreviation, N'-', CONVERT(nvarchar(10),
                    (SELECT ISNULL(MAX(DesignationId), 0) + 1 FROM dbo.DesignationMaster)))
            ELSE desired.Abbreviation
        END,
        desired.DesignationName,
        NULL,
        N'DealerEmployee',
        1,
        N'DesignationApplicabilityMigration',
        GETDATE()
    FROM @DealerDesignations desired
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.DesignationMaster existing
        CROSS APPLY
        (
            SELECT LOWER(
                REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                    LTRIM(RTRIM(existing.DesignationName)),
                    N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N'')
            ) AS Name
        ) normalized
        WHERE normalized.Name = desired.NormalizedName
           OR (desired.NormalizedName = N'salesexecutive' AND normalized.Name = N'salesexecutives')
    );

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
