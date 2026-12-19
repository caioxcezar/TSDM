-- Create Mirroring Endpoint
-- Press Ctrl+Shift+M to fill in the template parameters.

USE master;
GO
CREATE ENDPOINT <endpoint_name, sysname, MirroringEndpoint>
    STATE = STARTED
    AS TCP (LISTENER_PORT = <port, int, 5022>, LISTENER_IP = ALL)
    FOR DATABASE_MIRRORING (ROLE = <role, , ALL>, ENCRYPTION = REQUIRED ALGORITHM AES);
GO
