/*
    Maintenance for one BuildingManagement database.

    What it does (non-destructive):
      1. UPDATE STATISTICS WITH FULLSCAN for every user table.
      2. REORGANIZE indexes fragmented 10-30%, REBUILD above 30% (page_count > 1000 only).
      3. Prints the current missing-index suggestions for review, without creating anything.

    Run it in a maintenance window and take a verified backup first.
    REBUILD is offline here (ONLINE = OFF) because it must also work on Express/Standard.

    Usage:
        sqlcmd -S . -d BuildingManagement -E -i Maintenance-IndexesAndStatistics.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

PRINT '1/3 Updating statistics (FULLSCAN)...';
DECLARE @schema sysname, @table sysname, @sql nvarchar(max);
DECLARE table_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT s.name, t.name
    FROM sys.tables AS t
    JOIN sys.schemas AS s ON s.schema_id = t.schema_id
    WHERE t.is_ms_shipped = 0
    ORDER BY s.name, t.name;

OPEN table_cursor;
FETCH NEXT FROM table_cursor INTO @schema, @table;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'UPDATE STATISTICS ' + QUOTENAME(@schema) + N'.' + QUOTENAME(@table) + N' WITH FULLSCAN;';
    EXEC sys.sp_executesql @sql;
    FETCH NEXT FROM table_cursor INTO @schema, @table;
END
CLOSE table_cursor;
DEALLOCATE table_cursor;

PRINT '2/3 Reorganizing/rebuilding fragmented indexes...';
DECLARE @reorganizeThreshold float = 10.0;
DECLARE @rebuildThreshold float = 30.0;
DECLARE @index sysname, @fragmentation float;

DECLARE index_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT s.name, t.name, i.name, ps.avg_fragmentation_in_percent
    FROM sys.dm_db_index_physical_stats(DB_ID(), NULL, NULL, NULL, 'LIMITED') AS ps
    JOIN sys.indexes AS i ON i.object_id = ps.object_id AND i.index_id = ps.index_id
    JOIN sys.tables AS t ON t.object_id = ps.object_id
    JOIN sys.schemas AS s ON s.schema_id = t.schema_id
    WHERE i.name IS NOT NULL
      AND ps.page_count > 1000
      AND ps.avg_fragmentation_in_percent >= @reorganizeThreshold;

OPEN index_cursor;
FETCH NEXT FROM index_cursor INTO @schema, @table, @index, @fragmentation;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF @fragmentation >= @rebuildThreshold
        SET @sql = N'ALTER INDEX ' + QUOTENAME(@index) + N' ON ' + QUOTENAME(@schema) + N'.' + QUOTENAME(@table) + N' REBUILD WITH (ONLINE = OFF);';
    ELSE
        SET @sql = N'ALTER INDEX ' + QUOTENAME(@index) + N' ON ' + QUOTENAME(@schema) + N'.' + QUOTENAME(@table) + N' REORGANIZE;';

    PRINT @sql;
    EXEC sys.sp_executesql @sql;
    FETCH NEXT FROM index_cursor INTO @schema, @table, @index, @fragmentation;
END
CLOSE index_cursor;
DEALLOCATE index_cursor;

PRINT '3/3 Missing-index suggestions (review before creating any index):';
SELECT TOP (20)
    CONVERT(decimal(18, 2),
        migs.avg_total_user_cost * migs.avg_user_impact * (migs.user_seeks + migs.user_scans)) AS improvement_score,
    mid.statement AS table_name,
    mid.equality_columns,
    mid.inequality_columns,
    mid.included_columns
FROM sys.dm_db_missing_index_group_stats AS migs
JOIN sys.dm_db_missing_index_groups AS mig ON mig.index_group_handle = migs.group_handle
JOIN sys.dm_db_missing_index_details AS mid ON mid.index_handle = mig.index_handle
ORDER BY improvement_score DESC;
