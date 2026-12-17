IF OBJECT_ID(N'dbo.BGEmployeeMaster', N'U') IS NULL
BEGIN
    THROW 51000, 'dbo.BGEmployeeMaster was not found. Confirm the employee table name before applying this script.', 1;
END;
GO

IF EXISTS
(
    SELECT 1
    FROM sys.foreign_keys
    WHERE parent_object_id = OBJECT_ID(N'dbo.BGEmployeeMaster')
      AND referenced_object_id = OBJECT_ID(N'dbo.DesignationMaster')
      AND name = N'FK_BgEmployeeMaster_Designation'
)
    ALTER TABLE dbo.BGEmployeeMaster
        DROP CONSTRAINT FK_BgEmployeeMaster_Designation;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'DesignationId') IS NULL
BEGIN
    ALTER TABLE dbo.BGEmployeeMaster
        ADD DesignationId int NOT NULL
            CONSTRAINT DF_BgEmployeeMaster_DesignationId DEFAULT (0);
END;
GO

IF EXISTS
(
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.BGEmployeeMaster')
      AND name = N'DesignationId'
      AND TYPE_NAME(user_type_id) <> N'int'
)
BEGIN
    THROW 51001, 'dbo.BGEmployeeMaster.DesignationId must use INT.', 1;
END;

UPDATE dbo.BGEmployeeMaster
SET DesignationId = 0
WHERE DesignationId IS NULL;

IF EXISTS
(
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.BGEmployeeMaster')
      AND name = N'DesignationId'
      AND is_nullable = 1
)
    ALTER TABLE dbo.BGEmployeeMaster ALTER COLUMN DesignationId int NOT NULL;

DECLARE @DesignationDefaultName sysname;
DECLARE @DesignationDefaultDefinition nvarchar(4000);

SELECT @DesignationDefaultName = dc.name,
       @DesignationDefaultDefinition = dc.definition
FROM sys.default_constraints dc
INNER JOIN sys.columns c
    ON c.object_id = dc.parent_object_id
   AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID(N'dbo.BGEmployeeMaster')
  AND c.name = N'DesignationId';

IF @DesignationDefaultName IS NOT NULL
   AND REPLACE(REPLACE(REPLACE(REPLACE(@DesignationDefaultDefinition, N'(', N''), N')', N''), N' ', N''), N'+', N'') <> N'0'
BEGIN
    DECLARE @DropDesignationDefaultSql nvarchar(max) =
        N'ALTER TABLE dbo.BGEmployeeMaster DROP CONSTRAINT ' + QUOTENAME(@DesignationDefaultName);
    EXEC sys.sp_executesql @DropDesignationDefaultSql;
    SET @DesignationDefaultName = NULL;
END;

IF @DesignationDefaultName IS NULL
    ALTER TABLE dbo.BGEmployeeMaster
        ADD CONSTRAINT DF_BgEmployeeMaster_DesignationId DEFAULT (0) FOR DesignationId;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'PayrollCode') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD PayrollCode varchar(30) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'DateOfAnniversary') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD DateOfAnniversary date NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'PANNo') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD PANNo varchar(20) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'Qualification') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD Qualification varchar(100) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'LedgerCode') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD LedgerCode varchar(15) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'MethodOfPayment') IS NULL
BEGIN
    ALTER TABLE dbo.BGEmployeeMaster
        ADD MethodOfPayment int NOT NULL
            CONSTRAINT DF_BGEmployeeMaster_MethodOfPayment DEFAULT (0);
END;
GO

IF EXISTS
(
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.BGEmployeeMaster')
      AND name = N'MethodOfPayment'
      AND TYPE_NAME(user_type_id) <> N'int'
)
BEGIN
    THROW 51003, 'dbo.BGEmployeeMaster.MethodOfPayment must use INT.', 1;
END;

UPDATE dbo.BGEmployeeMaster
SET MethodOfPayment = 0
WHERE MethodOfPayment IS NULL;

IF EXISTS
(
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.BGEmployeeMaster')
      AND name = N'MethodOfPayment'
      AND is_nullable = 1
)
    ALTER TABLE dbo.BGEmployeeMaster ALTER COLUMN MethodOfPayment int NOT NULL;

DECLARE @PaymentDefaultName sysname;
DECLARE @PaymentDefaultDefinition nvarchar(4000);

SELECT @PaymentDefaultName = dc.name,
       @PaymentDefaultDefinition = dc.definition
FROM sys.default_constraints dc
INNER JOIN sys.columns c
    ON c.object_id = dc.parent_object_id
   AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID(N'dbo.BGEmployeeMaster')
  AND c.name = N'MethodOfPayment';

IF @PaymentDefaultName IS NOT NULL
   AND REPLACE(REPLACE(REPLACE(REPLACE(@PaymentDefaultDefinition, N'(', N''), N')', N''), N' ', N''), N'+', N'') <> N'0'
BEGIN
    DECLARE @DropPaymentDefaultSql nvarchar(max) =
        N'ALTER TABLE dbo.BGEmployeeMaster DROP CONSTRAINT ' + QUOTENAME(@PaymentDefaultName);
    EXEC sys.sp_executesql @DropPaymentDefaultSql;
    SET @PaymentDefaultName = NULL;
END;

IF @PaymentDefaultName IS NULL
    ALTER TABLE dbo.BGEmployeeMaster
        ADD CONSTRAINT DF_BGEmployeeMaster_MethodOfPayment DEFAULT (0) FOR MethodOfPayment;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'BankName') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD BankName varchar(70) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'IFSCCode') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD IFSCCode varchar(30) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'MICRCode') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD MICRCode varchar(30) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'AccountNo') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD AccountNo varchar(30) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'LoginRequired') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD LoginRequired char(1) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'DateOfExit') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD DateOfExit date NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'BaseLocation') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD BaseLocation varchar(30) NULL;
GO

IF COL_LENGTH(N'dbo.BGEmployeeMaster', N'ZoneCode') IS NULL
    ALTER TABLE dbo.BGEmployeeMaster ADD ZoneCode varchar(20) NULL;
GO
