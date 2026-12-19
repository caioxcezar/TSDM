-- Create Temporal Table
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE TABLE <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
(
    <key_column, sysname, Id> int NOT NULL PRIMARY KEY,
    ValidFrom datetime2 GENERATED ALWAYS AS ROW START NOT NULL,
    ValidTo datetime2 GENERATED ALWAYS AS ROW END NOT NULL,
    PERIOD FOR SYSTEM_TIME (ValidFrom, ValidTo)
)
WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = <schema_name, sysname, dbo>.<history_table, sysname, MyTableHistory>));
GO
