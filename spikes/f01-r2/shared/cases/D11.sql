SELECT SUSER_SNAME() AS login_name, DB_NAME() AS database_name,
       CONVERT(nvarchar(128), SERVERPROPERTY('EngineEdition')) AS engine_edition,
       (SELECT auth_scheme FROM sys.dm_exec_connections WHERE session_id = @@SPID) AS auth_scheme;
