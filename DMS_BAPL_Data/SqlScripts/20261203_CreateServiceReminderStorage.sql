IF OBJECT_ID(N'dbo.DMS_OldServiceReminder', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DMS_OldServiceReminder
    (
        SourceKey char(64) NOT NULL CONSTRAINT PK_DMS_OldServiceReminder PRIMARY KEY,
        DealerName nvarchar(200) NULL,
        DealerCode nvarchar(30) NOT NULL,
        Zone nvarchar(100) NULL,
        State nvarchar(100) NULL,
        City nvarchar(100) NULL,
        ChassisNo nvarchar(50) NOT NULL,
        InvoiceDate date NULL,
        CustomerName nvarchar(200) NULL,
        MobileNo nvarchar(30) NULL,
        Email nvarchar(256) NULL,
        Address nvarchar(2000) NULL,
        ServiceHead nvarchar(100) NULL,
        ServiceType nvarchar(100) NULL,
        Sequence int NOT NULL,
        DueDate date NOT NULL,
        ServiceDate date NULL,
        Status nvarchar(30) NOT NULL,
        ServicingDealer nvarchar(200) NULL,
        OdoReading decimal(18, 2) NULL,
        ImportedAt datetime2(7) NOT NULL CONSTRAINT DF_DMS_OldServiceReminder_ImportedAt DEFAULT (SYSUTCDATETIME())
    );

    CREATE INDEX IX_DMS_OldServiceReminder_DueDate_Dealer
        ON dbo.DMS_OldServiceReminder(DueDate, DealerCode)
        INCLUDE (ChassisNo, Sequence, Status, ServiceDate, ServiceType, CustomerName, MobileNo);

    CREATE INDEX IX_DMS_OldServiceReminder_Chassis_Sequence
        ON dbo.DMS_OldServiceReminder(ChassisNo, Sequence)
        INCLUDE (Status, ServiceDate, DueDate, ServicingDealer);
END;
