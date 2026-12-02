IF OBJECT_ID(N'dbo.NewVehicleWarrantyOverride', N'U') IS NULL
    THROW 50001, 'Run 20261201_CreateNewVehicleWarrantyOverride.sql first.', 1;

IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'HasImportedSnapshot') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride
        ADD HasImportedSnapshot bit NOT NULL
            CONSTRAINT DF_NewVehicleWarrantyOverride_HasImportedSnapshot DEFAULT (0);
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'DealerCode') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD DealerCode nvarchar(30) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'DealerName') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD DealerName nvarchar(200) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'City') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD City nvarchar(100) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'State') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD State nvarchar(100) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'ItemCode') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD ItemCode nvarchar(100) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'DisplayName') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD DisplayName nvarchar(200) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'ModelName') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD ModelName nvarchar(200) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'CustomerName') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD CustomerName nvarchar(200) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'CustomerMobileNo') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD CustomerMobileNo nvarchar(30) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'DateOfSale') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD DateOfSale date NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'VehicleType') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD VehicleType nvarchar(30) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'LastOdoReadingDate') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD LastOdoReadingDate date NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'OdoReadingAsPerLastDate') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD OdoReadingAsPerLastDate int NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'CurrentWarrantyStatusAsPerDate') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD CurrentWarrantyStatusAsPerDate nvarchar(50) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'CurrentWarrantyStatusAsPerOdo') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD CurrentWarrantyStatusAsPerOdo nvarchar(50) NULL;
IF COL_LENGTH(N'dbo.NewVehicleWarrantyOverride', N'FinalWarrantyStatus') IS NULL
    ALTER TABLE dbo.NewVehicleWarrantyOverride ADD FinalWarrantyStatus nvarchar(50) NULL;
