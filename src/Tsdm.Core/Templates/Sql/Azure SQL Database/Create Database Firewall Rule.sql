-- Create Database Firewall Rule
-- Press Ctrl+Shift+M to fill in the template parameters.

-- Run this in the user database the rule protects.
EXECUTE sp_set_database_firewall_rule
    @name = N'<rule_name, nvarchar(128), AllowClientRange>',
    @start_ip_address = '<start_ip_address, varchar(50), 192.0.2.1>',
    @end_ip_address = '<end_ip_address, varchar(50), 192.0.2.254>';
GO
