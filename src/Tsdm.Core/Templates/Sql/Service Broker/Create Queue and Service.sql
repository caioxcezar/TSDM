-- Create Queue and Service
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE QUEUE <schema_name, sysname, dbo>.<queue_name, sysname, RequestQueue>
    WITH STATUS = ON;
GO
CREATE SERVICE [<service_name, sysname, //Example/Service>]
    ON QUEUE <schema_name, sysname, dbo>.<queue_name, sysname, RequestQueue>
    ([<contract_name, sysname, //Example/Contract>]);
GO
