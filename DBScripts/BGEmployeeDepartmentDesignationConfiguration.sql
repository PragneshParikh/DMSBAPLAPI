SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.DepartmentMaster', N'IsBgEmployeeApplicable') IS NULL
    BEGIN
        ALTER TABLE dbo.DepartmentMaster
            ADD IsBgEmployeeApplicable bit NOT NULL
                CONSTRAINT DF_DepartmentMaster_IsBgEmployeeApplicable DEFAULT (0) WITH VALUES;
    END;

    DECLARE @SalesDepartmentId int;
    DECLARE @ServiceDepartmentId int;
    DECLARE @FinanceDepartmentId int;

    SELECT TOP (1) @SalesDepartmentId = DepartmentId
    FROM dbo.DepartmentMaster
    WHERE IsActive = 1
      AND UPPER(REPLACE(LTRIM(RTRIM(DepartmentName)), N' ', N'')) = N'SALES'
    ORDER BY DepartmentId;

    SELECT TOP (1) @ServiceDepartmentId = DepartmentId
    FROM dbo.DepartmentMaster
    WHERE IsActive = 1
      AND UPPER(REPLACE(LTRIM(RTRIM(DepartmentName)), N' ', N'')) IN (N'SERVICE', N'SERVICES')
    ORDER BY DepartmentId;

    SELECT TOP (1) @FinanceDepartmentId = DepartmentId
    FROM dbo.DepartmentMaster
    WHERE UPPER(REPLACE(LTRIM(RTRIM(DepartmentName)), N' ', N'')) = N'FINANCE'
    ORDER BY CASE WHEN IsActive = 1 THEN 0 ELSE 1 END, DepartmentId;

    IF @FinanceDepartmentId IS NULL
    BEGIN
        DECLARE @FinanceAbbreviation nvarchar(50) = N'FINANCE';
        DECLARE @FinanceAbbreviationSuffix int = 1;

        WHILE EXISTS
        (
            SELECT 1
            FROM dbo.DepartmentMaster
            WHERE Abbreviation = @FinanceAbbreviation
        )
        BEGIN
            SET @FinanceAbbreviation = CONCAT(N'FINANCE-', @FinanceAbbreviationSuffix);
            SET @FinanceAbbreviationSuffix += 1;
        END;

        INSERT INTO dbo.DepartmentMaster
            (Abbreviation, DepartmentName, IsActive, CreatedBy, CreatedDate)
        VALUES
            (@FinanceAbbreviation, N'Finance', 1, N'BGEmployeeDepartmentSetup', GETDATE());

        SET @FinanceDepartmentId = CONVERT(int, SCOPE_IDENTITY());
    END
    ELSE IF NOT EXISTS
    (
        SELECT 1
        FROM dbo.DepartmentMaster
        WHERE DepartmentId = @FinanceDepartmentId
          AND IsActive = 1
    )
    BEGIN
        UPDATE dbo.DepartmentMaster
        SET IsActive = 1,
            ModifiedBy = N'BGEmployeeDepartmentSetup',
            ModifiedDate = GETDATE()
        WHERE DepartmentId = @FinanceDepartmentId;
    END;

    IF @SalesDepartmentId IS NULL
        THROW 50001, 'Active Sales department was not found in DepartmentMaster.', 1;
    IF @ServiceDepartmentId IS NULL
        THROW 50002, 'Active Service department was not found in DepartmentMaster.', 1;

    EXEC sys.sp_executesql
        N'UPDATE dbo.DepartmentMaster
          SET IsBgEmployeeApplicable =
              CASE WHEN DepartmentId IN (@SalesDepartmentId, @ServiceDepartmentId, @FinanceDepartmentId)
                   THEN 1 ELSE 0 END;',
        N'@SalesDepartmentId int, @ServiceDepartmentId int, @FinanceDepartmentId int',
        @SalesDepartmentId = @SalesDepartmentId,
        @ServiceDepartmentId = @ServiceDepartmentId,
        @FinanceDepartmentId = @FinanceDepartmentId;

    DECLARE @DesiredDesignations TABLE
    (
        DepartmentId int NOT NULL,
        DesignationName nvarchar(150) NOT NULL,
        Abbreviation nvarchar(50) NOT NULL
    );

    INSERT INTO @DesiredDesignations (DepartmentId, DesignationName, Abbreviation)
    VALUES
        (@SalesDepartmentId, N'Commando', N'BGE-SALES-COMMANDO'),
        (@SalesDepartmentId, N'TSM', N'BGE-SALES-TSM'),
        (@SalesDepartmentId, N'RSM', N'BGE-SALES-RSM'),
        (@SalesDepartmentId, N'ZSM', N'BGE-SALES-ZSM'),
        (@SalesDepartmentId, N'VP', N'BGE-SALES-VP'),
        (@SalesDepartmentId, N'GM', N'BGE-SALES-GM'),
        (@ServiceDepartmentId, N'Warranty Check Person', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-WCP')),
        (@ServiceDepartmentId, N'Engineer', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-ENGINEER')),
        (@ServiceDepartmentId, N'Service Engineer', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-SERVICE-ENGINEER')),
        (@ServiceDepartmentId, N'Sr Engineer', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-SR-ENGINEER')),
        (@ServiceDepartmentId, N'TSM', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-TSM')),
        (@ServiceDepartmentId, N'RSM', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-RSM')),
        (@ServiceDepartmentId, N'ZSM', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-ZSM')),
        (@ServiceDepartmentId, N'NH', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-NH')),
        (@ServiceDepartmentId, N'VP', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-VP')),
        (@ServiceDepartmentId, N'GM', CONCAT(N'BGE-SRV-', @ServiceDepartmentId, N'-GM')),
        (@FinanceDepartmentId, N'Warranty Check Person', N'BGE-FINANCE-WCP');

    UPDATE existing
    SET IsActive = 1,
        ModifiedBy = N'BGEmployeeDesignationSetup',
        ModifiedDate = GETDATE()
    FROM dbo.DesignationMaster existing
    INNER JOIN @DesiredDesignations desired
        ON desired.DepartmentId = existing.DepartmentId
       AND UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
            LTRIM(RTRIM(existing.DesignationName)),
            N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N'')) =
           UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
            LTRIM(RTRIM(desired.DesignationName)),
            N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N''))
    WHERE existing.ApplicableTo = N'BGEmployee'
      AND existing.IsActive = 0;

    UPDATE existing
    SET IsActive = 0,
        ModifiedBy = N'BGEmployeeDesignationSetup',
        ModifiedDate = GETDATE()
    FROM dbo.DesignationMaster existing
    WHERE existing.ApplicableTo = N'BGEmployee'
      AND existing.IsActive = 1
      AND NOT EXISTS
      (
          SELECT 1
          FROM @DesiredDesignations desired
          WHERE desired.DepartmentId = existing.DepartmentId
            AND UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                LTRIM(RTRIM(existing.DesignationName)),
                N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N'')) =
                UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                LTRIM(RTRIM(desired.DesignationName)),
                N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/',
                N''))
      );

    UPDATE existing
    SET ApplicableTo = N'DealerEmployee',
        ModifiedBy = N'BGEmployeeDesignationSetup',
        ModifiedDate = GETDATE()
    FROM dbo.DesignationMaster existing
    WHERE existing.ApplicableTo = N'Both'
      AND NOT EXISTS
      (
          SELECT 1
          FROM @DesiredDesignations desired
          WHERE desired.DepartmentId = existing.DepartmentId
            AND UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                LTRIM(RTRIM(existing.DesignationName)),
                N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N'')) =
                UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                LTRIM(RTRIM(desired.DesignationName)),
                N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N''))
      );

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
                THEN CONCAT(desired.Abbreviation, N'-', desired.DepartmentId, N'-',
                    ROW_NUMBER() OVER (ORDER BY desired.DepartmentId, desired.DesignationName))
            ELSE desired.Abbreviation
        END,
        desired.DesignationName,
        desired.DepartmentId,
        N'BGEmployee',
        1,
        N'BGEmployeeDesignationSetup',
        GETDATE()
    FROM @DesiredDesignations desired
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.DesignationMaster existing
        WHERE existing.DepartmentId = desired.DepartmentId
          AND existing.IsActive = 1
          AND existing.ApplicableTo IN (N'BGEmployee', N'Both')
          AND UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
              LTRIM(RTRIM(existing.DesignationName)),
              N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N'')) =
              UPPER(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
              LTRIM(RTRIM(desired.DesignationName)),
              N' ', N''), N'.', N''), N'-', N''), N'_', N''), N'/', N''))
    );

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
