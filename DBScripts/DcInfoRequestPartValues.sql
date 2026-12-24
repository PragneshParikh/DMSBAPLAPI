/*
    Adds per-part quantity and price/tax snapshots to DC Info requests.
    Run against the Identity database used by BAPLdbIdentityContext before deploying
    the matching API and Angular changes. DcInfoRequestHistory remains the single audit log.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.DcInfoRequestParts', N'U') IS NULL
BEGIN
    ;THROW 50000, 'Create the DC Info request part table before applying this update.', 1;
END;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'Quantity') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD Quantity int NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_Quantity DEFAULT (1) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'Rate') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD Rate decimal(18,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_Rate DEFAULT (0) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'CgstPercent') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD CgstPercent decimal(9,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_CgstPercent DEFAULT (0) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'CgstAmount') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD CgstAmount decimal(18,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_CgstAmount DEFAULT (0) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'SgstPercent') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD SgstPercent decimal(9,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_SgstPercent DEFAULT (0) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'SgstAmount') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD SgstAmount decimal(18,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_SgstAmount DEFAULT (0) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'IgstPercent') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD IgstPercent decimal(9,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_IgstPercent DEFAULT (0) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'IgstAmount') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD IgstAmount decimal(18,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_IgstAmount DEFAULT (0) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'Amount') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD Amount decimal(18,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_Amount DEFAULT (0) WITH VALUES;

IF COL_LENGTH(N'dbo.DcInfoRequestParts', N'Mrp') IS NULL
    ALTER TABLE dbo.DcInfoRequestParts
        ADD Mrp decimal(18,2) NOT NULL
            CONSTRAINT DF_DcInfoRequestParts_Mrp DEFAULT (0) WITH VALUES;

COMMIT TRANSACTION;
