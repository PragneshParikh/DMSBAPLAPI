/*
    Allows the existing "Accessories" Parts PO sub-order type.
    Run against the DMS database before using the matching API build.
*/
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.PurchaseOrder', N'SubOrderType') IS NULL
    BEGIN
        THROW 51000, 'dbo.PurchaseOrder.SubOrderType does not exist.', 1;
    END;

    ALTER TABLE dbo.PurchaseOrder
        ALTER COLUMN SubOrderType varchar(20) NULL;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
