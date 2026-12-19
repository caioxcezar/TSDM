-- Create Parquet Format
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE EXTERNAL FILE FORMAT <file_format_name, sysname, ParquetFormat>
WITH (FORMAT_TYPE = PARQUET);
GO
