-- 31.12.2026 Speed of the job card Chassis / Reg No search (B2B and B2C). Adds indexes only (no data change).
-- Safe to run again. Building an index on a big table takes a while: run it outside working hours.
-- An index is skipped when the table or column is missing, or the column is (n)varchar(MAX) (cannot be indexed).
SET NOCOUNT ON;
DECLARE @list TABLE (Tbl sysname, Col sysname, Ix sysname, Inc nvarchar(400));
INSERT @list VALUES
 ('ServicehistoryNewDMS', 'ChassisNo',   'IX_SHNewDMS_ChassisNo',  'JobDate, DealerCode, RegNo, KMS'),
 ('ServicehistoryNewDMS', 'RegNo',       'IX_SHNewDMS_RegNo',      'ChassisNo, DealerCode'),
 ('ServicehistoryNewDMS', 'DealerCode',  'IX_SHNewDMS_DealerCode', 'ChassisNo, RegNo'),
 ('VehicleSaleBillDetails', 'ChassisNo', 'IX_VSBD_ChassisNo',      'RegNo, VehicleSaleBillId'),
 ('VehicleSaleBillDetails', 'RegNo',     'IX_VSBD_RegNo',          'ChassisNo'),
 ('JobCardCustomer', 'ChassisNo',        'IX_JCC_ChassisNo',       'RegisterNo, JobCardHeaderId'),
 ('JobCardCustomer', 'RegisterNo',       'IX_JCC_RegisterNo',      'ChassisNo'),
 ('JobCardServiceHistory', 'ChassisNo',  'IX_JCSH_ChassisNo',      'RegNo'),
 ('JobCardServiceHistory', 'RegNo',      'IX_JCSH_RegNo',          'ChassisNo'),
 ('ChassisDetails', 'RegNo',             'IX_ChassisDetails_RegNo','ChassisNo'),
 ('DMS_VehicleSales', 'ChassisNo',       'IX_DMSVS_ChassisNo',     'DealerCode'),
 ('JobCardHeader', 'Chassisno',          'IX_JCH_Chassisno',       'IsDelete, IsMaterialTransfer, CreatedDate, Vehiclekms');

DECLARE @t sysname, @c sysname, @ix sysname, @inc nvarchar(400), @sql nvarchar(max), @incOk nvarchar(400);
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR SELECT Tbl, Col, Ix, Inc FROM @list;
OPEN cur; FETCH NEXT FROM cur INTO @t, @c, @ix, @inc;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF OBJECT_ID('dbo.' + @t) IS NULL
        PRINT CONCAT('skip ', @ix, ': table dbo.', @t, ' not found');
    ELSE IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.' + @t) AND name = @c AND max_length <> -1)
        PRINT CONCAT('skip ', @ix, ': column ', @c, ' missing or MAX');
    ELSE IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.' + @t) AND name = @ix)
        PRINT CONCAT('exists ', @ix);
    ELSE
    BEGIN
        -- keep only INCLUDE columns that exist
        SELECT @incOk = STRING_AGG(QUOTENAME(LTRIM(RTRIM(s.value))), ', ')
        FROM STRING_SPLIT(@inc, ',') s
        WHERE EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.' + @t) AND name = LTRIM(RTRIM(s.value)))
          AND LTRIM(RTRIM(s.value)) <> @c;
        SET @sql = CONCAT('CREATE NONCLUSTERED INDEX ', QUOTENAME(@ix), ' ON dbo.', QUOTENAME(@t), ' (', QUOTENAME(@c), ')',
                          CASE WHEN @incOk IS NULL THEN '' ELSE ' INCLUDE (' + @incOk + ')' END);
        BEGIN TRY EXEC (@sql); PRINT CONCAT('created ', @ix); END TRY
        BEGIN CATCH PRINT CONCAT('failed ', @ix, ': ', ERROR_MESSAGE()); END CATCH
    END
    FETCH NEXT FROM cur INTO @t, @c, @ix, @inc;
END
CLOSE cur; DEALLOCATE cur;
