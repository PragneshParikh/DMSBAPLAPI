/*
    Adds General Manager approval fields for B2B Parts Purchase Orders.
    Run against the DMS database before deploying the matching API and Angular changes.
*/
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.PurchaseOrder', N'ApprovalStatus') IS NULL
        ALTER TABLE dbo.PurchaseOrder ADD ApprovalStatus nvarchar(30) NULL;
    IF COL_LENGTH(N'dbo.PurchaseOrder', N'ApprovalReason') IS NULL
        ALTER TABLE dbo.PurchaseOrder ADD ApprovalReason nvarchar(2000) NULL;
    IF COL_LENGTH(N'dbo.PurchaseOrder', N'ApprovalRequestedBy') IS NULL
        ALTER TABLE dbo.PurchaseOrder ADD ApprovalRequestedBy nvarchar(450) NULL;
    IF COL_LENGTH(N'dbo.PurchaseOrder', N'ApprovalRequestedAt') IS NULL
        ALTER TABLE dbo.PurchaseOrder ADD ApprovalRequestedAt datetime2 NULL;
    IF COL_LENGTH(N'dbo.PurchaseOrder', N'ApprovalReviewedBy') IS NULL
        ALTER TABLE dbo.PurchaseOrder ADD ApprovalReviewedBy nvarchar(450) NULL;
    IF COL_LENGTH(N'dbo.PurchaseOrder', N'ApprovalReviewedByName') IS NULL
        ALTER TABLE dbo.PurchaseOrder ADD ApprovalReviewedByName nvarchar(200) NULL;
    IF COL_LENGTH(N'dbo.PurchaseOrder', N'ApprovalReviewedAt') IS NULL
        ALTER TABLE dbo.PurchaseOrder ADD ApprovalReviewedAt datetime2 NULL;

    EXEC sys.sp_executesql N'
    UPDATE dbo.PurchaseOrder
    SET ApprovalStatus = CASE
            WHEN UPPER(LTRIM(RTRIM(ISNULL(TransactionType, '''')))) = N''B2B''
                 AND UPPER(LTRIM(RTRIM(ISNULL(OrderType, '''')))) = N''SPARES''
                THEN CASE WHEN Status = 1 THEN N''Approved'' ELSE N''Pending'' END
            ELSE N''NotRequired''
        END,
        ApprovalRequestedBy = CASE
            WHEN UPPER(LTRIM(RTRIM(ISNULL(TransactionType, '''')))) = N''B2B''
                 AND UPPER(LTRIM(RTRIM(ISNULL(OrderType, '''')))) = N''SPARES''
                THEN CreatedBy
            ELSE NULL
        END,
        ApprovalRequestedAt = CASE
            WHEN UPPER(LTRIM(RTRIM(ISNULL(TransactionType, '''')))) = N''B2B''
                 AND UPPER(LTRIM(RTRIM(ISNULL(OrderType, '''')))) = N''SPARES''
                THEN CreatedDate
            ELSE NULL
        END
    WHERE ApprovalStatus IS NULL;';

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.default_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.PurchaseOrder')
          AND name = N'DF_PurchaseOrder_ApprovalStatus'
    )
        EXEC(N'ALTER TABLE dbo.PurchaseOrder
            ADD CONSTRAINT DF_PurchaseOrder_ApprovalStatus
            DEFAULT (N''NotRequired'') FOR ApprovalStatus;');

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.PurchaseOrder')
          AND name = N'CK_PurchaseOrder_ApprovalStatus'
    )
        EXEC(N'ALTER TABLE dbo.PurchaseOrder WITH CHECK
            ADD CONSTRAINT CK_PurchaseOrder_ApprovalStatus
            CHECK (ApprovalStatus IN (N''Pending'', N''Approved'', N''Rejected'', N''NotRequired''));');

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.PurchaseOrder')
          AND name = N'IX_PurchaseOrder_ApprovalStatus_TransactionType'
    )
        EXEC(N'CREATE INDEX IX_PurchaseOrder_ApprovalStatus_TransactionType
            ON dbo.PurchaseOrder (OrderType, TransactionType, ApprovalStatus, CreatedDate);');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
