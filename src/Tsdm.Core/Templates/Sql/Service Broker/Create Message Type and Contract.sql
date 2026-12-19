-- Create Message Type and Contract
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
CREATE MESSAGE TYPE [<message_type_name, sysname, //Example/Request>]
    VALIDATION = <validation, , WELL_FORMED_XML>;
GO
CREATE CONTRACT [<contract_name, sysname, //Example/Contract>]
    ([<message_type_name, sysname, //Example/Request>] SENT BY INITIATOR);
GO
