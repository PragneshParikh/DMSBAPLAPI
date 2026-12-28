SET XACT_ABORT ON;

IF NOT EXISTS
(
    SELECT 1
    FROM dbo.MenuMaster
    WHERE PathName = N'/parts-po-approval'
)
BEGIN
    INSERT dbo.MenuMaster
        (MenuName, ParentMenuId, PathName, SerialNo, ModuleName, CreatedBy, CreatedDate)
    VALUES
        (N'Parts PO Approval', 114, N'/parts-po-approval', 44, N'workshop',
         N'PartsPoApprovalMenu', GETDATE());
END;

SELECT Id, MenuName, ParentMenuId, PathName, SerialNo, ModuleName
FROM dbo.MenuMaster
WHERE PathName = N'/parts-po-approval';
