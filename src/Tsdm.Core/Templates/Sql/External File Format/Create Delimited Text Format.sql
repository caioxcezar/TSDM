-- Create Delimited Text Format
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE EXTERNAL FILE FORMAT <file_format_name, sysname, CsvFormat>
WITH (
    FORMAT_TYPE = DELIMITEDTEXT,
    FORMAT_OPTIONS (FIELD_TERMINATOR = '<field_terminator, nvarchar(10), ,>', FIRST_ROW = <first_row, int, 2>)
);
GO
