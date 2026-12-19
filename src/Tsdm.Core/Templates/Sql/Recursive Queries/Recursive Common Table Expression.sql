-- Recursive Common Table Expression
-- Press Ctrl+Shift+M to fill in the template parameters.

USE <database_name, sysname, MyDatabase>;
GO
WITH hierarchy AS
(
    SELECT <key_column, sysname, Id>, <parent_column, sysname, ParentId>, 0 AS depth
    FROM <schema_name, sysname, dbo>.<table_name, sysname, MyTable>
    WHERE <parent_column, sysname, ParentId> IS NULL
    UNION ALL
    SELECT child.<key_column, sysname, Id>, child.<parent_column, sysname, ParentId>, parent.depth + 1
    FROM <schema_name, sysname, dbo>.<table_name, sysname, MyTable> AS child
    INNER JOIN hierarchy AS parent ON child.<parent_column, sysname, ParentId> = parent.<key_column, sysname, Id>
)
SELECT * FROM hierarchy
OPTION (MAXRECURSION <max_recursion, int, 100>);
GO
