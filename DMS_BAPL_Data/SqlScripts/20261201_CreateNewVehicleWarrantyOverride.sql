IF OBJECT_ID(N'dbo.NewVehicleWarrantyOverride', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.NewVehicleWarrantyOverride
    (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_NewVehicleWarrantyOverride PRIMARY KEY,
        ChassisNo nvarchar(50) NOT NULL,
        HasImportedSnapshot bit NOT NULL CONSTRAINT DF_NewVehicleWarrantyOverride_HasImportedSnapshot DEFAULT (0),
        DealerCode nvarchar(30) NULL,
        DealerName nvarchar(200) NULL,
        City nvarchar(100) NULL,
        State nvarchar(100) NULL,
        ItemCode nvarchar(100) NULL,
        DisplayName nvarchar(200) NULL,
        ModelName nvarchar(200) NULL,
        CustomerName nvarchar(200) NULL,
        CustomerMobileNo nvarchar(30) NULL,
        DateOfSale date NULL,
        VehicleType nvarchar(30) NULL,
        VehicleStandardWarrantyMonths int NULL,
        VehicleStandardWarrantyOdo int NULL,
        VehicleExtendedWarrantyName nvarchar(200) NULL,
        VehicleExtendedWarrantyMonths int NULL,
        VehicleExtendedWarrantyOdo decimal(18, 2) NULL,
        DateOfStandardWarrantyExpiry date NULL,
        DateOfExtendedWarrantyExpiry date NULL,
        LastOdoReadingDate date NULL,
        OdoReadingAsPerLastDate int NULL,
        CurrentWarrantyStatusAsPerDate nvarchar(50) NULL,
        CurrentWarrantyStatusAsPerOdo nvarchar(50) NULL,
        FinalWarrantyStatus nvarchar(50) NULL,
        CreatedDate datetime2(7) NOT NULL,
        CreatedBy nvarchar(100) NOT NULL,
        UpdatedDate datetime2(7) NULL,
        UpdatedBy nvarchar(100) NULL
    );

    CREATE UNIQUE INDEX UX_NewVehicleWarrantyOverride_ChassisNo
        ON dbo.NewVehicleWarrantyOverride(ChassisNo);
END;
