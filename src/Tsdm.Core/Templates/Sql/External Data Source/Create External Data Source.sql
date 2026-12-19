-- Create External Data Source
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE EXTERNAL DATA SOURCE <data_source_name, sysname, MyDataSource>
WITH (
    LOCATION = '<location, nvarchar(4000), s3://storage.example.com/bucket>',
    CREDENTIAL = <credential_name, sysname, MyCredential>
);
GO
