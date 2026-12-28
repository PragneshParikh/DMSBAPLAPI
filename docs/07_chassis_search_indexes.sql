-- 28.12.2026  DMS database (BAPLDMSvad) - indexes for the job card "Select Chassis" search
-- The chassis search looks up, for each matching chassis, its latest battery details, its last job card and a reg no
-- from the service history. Without an index on the chassis column each look-up reads the whole table.
-- SAFE: only adds an index when the table has none starting with that column. Run outside working hours
-- (creating an index on a big table takes a while). Shows what it did at the end.
SET NOCOUNT ON;
DECLARE @t TABLE (TableName sysname, ColumnName sysname, IndexName sysname);
INSERT @t VALUES
  ('JobCardServiceHistory', 'ChassisNo', 'IX_JobCardServiceHistory_ChassisNo'),
  ('ChassisBatteryDetails', 'ChassisNo', 'IX_ChassisBatteryDetails_ChassisNo'),
  ('JobCardHeader',         'Chassisno', 'IX_JobCardHeader_Chassisno');

DECLARE @tbl sysname, @col sysname, @ix sysname, @sql nvarchar(max);
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT TableName, ColumnName, IndexName FROM @t;
OPEN c; FETCH NEXT FROM c INTO @tbl, @col, @ix;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF OBJECT_ID('dbo.' + @tbl) IS NULL OR COL_LENGTH('dbo.' + @tbl, @col) IS NULL
        PRINT CONCAT('skipped ', @tbl, '.', @col, ' (table or column not found)');
    ELSE IF EXISTS (SELECT 1 FROM sys.indexes i
                    JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal = 1
                    JOIN sys.columns cl ON cl.object_id = ic.object_id AND cl.column_id = ic.column_id
                    WHERE i.object_id = OBJECT_ID('dbo.' + @tbl) AND cl.name = @col)
        PRINT CONCAT('ok      ', @tbl, '.', @col, ' already has an index');
    ELSE IF COL_LENGTH('dbo.' + @tbl, @col) = -1
        PRINT CONCAT('skipped ', @tbl, '.', @col, ' (nvarchar(max) - cannot be indexed)');
    ELSE
    BEGIN
        SET @sql = N'CREATE NONCLUSTERED INDEX ' + QUOTENAME(@ix) + N' ON dbo.' + QUOTENAME(@tbl) + N' (' + QUOTENAME(@col) + N');';
        EXEC sp_executesql @sql;
        PRINT CONCAT('added   ', @ix);
    END
    FETCH NEXT FROM c INTO @tbl, @col, @ix;
END
CLOSE c; DEALLOCATE c;
