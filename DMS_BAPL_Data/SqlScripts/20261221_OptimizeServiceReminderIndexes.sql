USE [BAPLDMSvad];
GO

-- Check for equivalent indexes under other names before running this script.
IF OBJECT_ID(N'dbo.JobCardCustomer', N'U') IS NOT NULL
   AND NOT EXISTS
   (
       SELECT 1
       FROM sys.columns
       WHERE object_id = OBJECT_ID(N'dbo.JobCardCustomer')
         AND name = N'ServiceReminderChassisNo'
   )
BEGIN
    ALTER TABLE dbo.JobCardCustomer
        ADD ServiceReminderChassisNo AS (UPPER(LTRIM(RTRIM(ChassisNo)))) PERSISTED;
END;
GO

IF OBJECT_ID(N'dbo.VehicleSaleBillDetails', N'U') IS NOT NULL
   AND NOT EXISTS
   (
       SELECT 1
       FROM sys.columns
       WHERE object_id = OBJECT_ID(N'dbo.VehicleSaleBillDetails')
         AND name = N'ServiceReminderChassisNo'
   )
BEGIN
    ALTER TABLE dbo.VehicleSaleBillDetails
        ADD ServiceReminderChassisNo AS (UPPER(LTRIM(RTRIM(ChassisNo)))) PERSISTED;
END;
GO

IF OBJECT_ID(N'dbo.DMS_OldServiceReminder', N'U') IS NOT NULL
   AND NOT EXISTS
   (
       SELECT 1
       FROM sys.columns
       WHERE object_id = OBJECT_ID(N'dbo.DMS_OldServiceReminder')
         AND name = N'ServiceReminderChassisNo'
   )
BEGIN
    ALTER TABLE dbo.DMS_OldServiceReminder
        ADD ServiceReminderChassisNo AS (UPPER(LTRIM(RTRIM(ChassisNo)))) PERSISTED;
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.JobCardCustomer')
      AND name = N'IX_JobCardCustomer_ServiceReminderChassisNo'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_JobCardCustomer_ServiceReminderChassisNo
        ON dbo.JobCardCustomer (ServiceReminderChassisNo, JobCardHeaderId);
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.VehicleSaleBillDetails')
      AND name = N'IX_VehicleSaleBillDetails_ServiceReminderChassisNo'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_VehicleSaleBillDetails_ServiceReminderChassisNo
        ON dbo.VehicleSaleBillDetails (ServiceReminderChassisNo, VehicleSaleBillId);
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.VehicleSaleBillDetails')
      AND name = N'IX_VehicleSaleBillDetails_ServiceReminderHeader'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_VehicleSaleBillDetails_ServiceReminderHeader
        ON dbo.VehicleSaleBillDetails (VehicleSaleBillId)
        INCLUDE (ChassisNo, ItemCode, ModelName);
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.VehicleSaleBillHeader')
      AND name = N'IX_VehicleSaleBillHeader_ServiceReminder'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_VehicleSaleBillHeader_ServiceReminder
        ON dbo.VehicleSaleBillHeader (SaleDate, DealerCode)
        INCLUDE (LedgerId)
        WHERE IsDeleted = 0 AND Status = 'Invoiced';
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DMS_OldServiceReminder')
      AND name = N'IX_DMS_OldServiceReminder_ServiceReminderChassisNo'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_DMS_OldServiceReminder_ServiceReminderChassisNo
        ON dbo.DMS_OldServiceReminder (ServiceReminderChassisNo, DealerCode, Sequence)
        INCLUDE (DueDate, Status, ServiceDate);
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.ModelwiseServiceSchedule')
      AND name = N'IX_ModelwiseServiceSchedule_ServiceReminder'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_ModelwiseServiceSchedule_ServiceReminder
        ON dbo.ModelwiseServiceSchedule (OEMModelId, EffectiveDate, Seqno, Id)
        INCLUDE (DaysFrom, ServiceHead, ServiceType);
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DMS_VehicleSales')
      AND name = N'IX_DMS_VehicleSales_InvoiceDate_Chassis'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_DMS_VehicleSales_InvoiceDate_Chassis
        ON dbo.DMS_VehicleSales (InvoiceDate, ChassisNo, Id)
        INCLUDE (DealerCode, OEMModel);
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DMS_ServiceHistory')
      AND name = N'IX_DMS_ServiceHistory_Chassis_JobType_JobDate'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_DMS_ServiceHistory_Chassis_JobType_JobDate
        ON dbo.DMS_ServiceHistory (ChassisNo, JobType, JobDate DESC, Id DESC)
        INCLUDE (CompName, KMS);
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.DMS_OldServiceReminder')
      AND name = N'IX_DMS_OldServiceReminder_Availed_Chassis_Dealer_Sequence'
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_DMS_OldServiceReminder_Availed_Chassis_Dealer_Sequence
        ON dbo.DMS_OldServiceReminder (ChassisNo, DealerCode, Sequence DESC)
        WHERE Status = N'Availed' AND ServiceDate IS NOT NULL;
END;
GO
