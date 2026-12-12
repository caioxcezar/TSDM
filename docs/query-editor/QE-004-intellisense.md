# QE-004 IntelliSense

## 1. ID & name
`QE-004` IntelliSense

## 2. Purpose
Editing assistance in the query editor: completion lists, word completion, quick info tooltips,
parameter info, syntax error squiggles and the Error List, backed by a per-connection metadata
cache.

## 3. Phase / Priority
Phase 1. Priority: must for keyword and object-name completion (List Members / Complete Word),
enable toggle and cache refresh. Should for quick info, parameter info, squiggles, Error List.

## 4. Layout

### Completion list
```
SELECT c.Na|
          +--------------------------------+
          | ▯ Name                         |   icon per kind (OE-003 keys), name
          | ▯ NameStyle                    |
          | ƒ NCHAR                        |
          +--------------------------------+   max 9 rows visible, scrollable, 250–500 px wide
```
Appears below the caret (above when there is no room).

### Quick info tooltip
```
+---------------------------------------------+
| column Name(nvarchar(50), not null)         |
+---------------------------------------------+
```

### Parameter info tooltip
```
+--------------------------------------------------------------------+
| DATEADD(datepart, **number int**, date datetime) RETURNS datetime  |   current parameter in bold
+--------------------------------------------------------------------+
```

### Error List (tool window, bottom dock, hidden by default)
```
| Error List                                                      ▾ 📌 X |
| [⛔ 2 Errors] [⚠ 0 Warnings]                          Search: [      ] |
+----+------------------------------------+----------------+------+------+
|    | Description                        | File           | Line | Col  |
| ⛔ | Incorrect syntax near 'FORM'.      | SQLQuery1.sql  | 1    | 10   |
| ⛔ | Invalid object name 'dbo.Custmer'. | SQLQuery1.sql  | 3    | 15   |
```

## 5. Controls

| Control | Type | Behavior |
| --- | --- | --- |
| IntelliSense Enabled | toggle (toolbar, Query menu, context menu; Ctrl+B, Ctrl+I) | Per editor. Default from options (on). Off hides all features of this spec for that editor. Documented as on by default. |
| Completion list | popup list | See Behavior. |
| Quick info | tooltip | Hover 500 ms or Ctrl+K, Ctrl+I. |
| Parameter info | tooltip | Typing `(` or `,` in a call, or Ctrl+Shift+Space. |
| Squiggles | text decoration | Red wavy underline under error ranges; hover shows the message. |
| Error List | tool window | Double-click a row moves the caret to the location. Toggle buttons filter by severity. |

Options (DLG-010 ▸ Text Editor ▸ Transact-SQL ▸ IntelliSense; documented items):

| Option | Default | Meaning |
| --- | --- | --- |
| Enable IntelliSense | on | Master switch for new editors. |
| Underline errors | on | Squiggles. |
| Outline statements | on | QE-002 outlining. |
| Maximum script size | `1 MB` (list: `100 KB`, `500 KB`, `1 MB`, `2 MB`, `5 MB`, `Unlimited`) | Above it, IntelliSense features are off for that script. |
| Casing for built-in function names | `Upper case` (list: `Upper case`, `Lower case`); an info line under it shows `Example: DATEADD` | Case used when inserting function names. |

and (Text Editor ▸ Transact-SQL ▸ General, statement completion): Auto list members (on),
Parameter information (on). With Auto list members off, the list appears only on Ctrl+J /
Ctrl+Space.

## 6. Menus & context menus
Edit ▸ IntelliSense (SH-002): List Members, Parameter Info, Quick Info, Complete Word, Refresh
Local Cache, Insert Snippet, Surround With.

## 7. Behavior

### When it is active
All of: the editor's toggle is on; the editor is connected; not in SQLCMD mode (documented
limitation); script size ≤ the maximum; engine version supported. Otherwise only keyword
coloring (QE-002) remains. TSDM measures the script size as the editor text's UTF-8 byte count,
with 1 KB = 1024 bytes, and checks it again whenever IntelliSense would run. Turning the toggle off,
switching to SQLCMD mode or growing past the maximum closes an open completion list. The source's troubleshooting page lists further cases where
completion is unavailable: inside comments and string literals, in code after an unrecoverable
syntax error above the caret †, and for encrypted or not-yet-cached objects.

### Metadata cache (documented as "local cache")
1. Built per editor connection on first need, asynchronously, per database in use: schemas,
   tables, views, columns, procedures, functions, parameters, types, synonyms, database names.
2. Not refreshed automatically. **Refresh Local Cache** (Ctrl+Shift+R) rebuilds it; needed
   after objects are created or altered, otherwise new names get squiggles (documented
   behavior).
3. Changing database (USE or selector) loads that database's metadata on demand.
4. While the cache loads, keyword completion works and object completion shows what is loaded;
   no modal wait.

### Completion list (List Members)
1. Triggers: typing an identifier character at a position where a name or keyword can start
   (after 1 character †); typing `.` after a schema, table, alias or database name; Ctrl+J.
2. Content depends on context: after `FROM`/`JOIN`/`INTO`/`UPDATE` → tables, views,
   table-valued functions, schemas, databases; after `alias.` or `table.` → that object's
   columns; after `schema.` → objects in the schema; after `EXEC` → procedures; in expressions →
   columns of tables in the statement's FROM clause, functions, variables declared above;
   elsewhere → keywords valid at that point. TSDM adds these contexts from the T-SQL grammar of
   the statements in *Syntax and reference errors* 5 †:
   - after `USE` → databases only;
   - inside a parenthesized table source (`FROM (`, `JOIN (`, `APPLY (`, `FROM t, (`, nested `((`)
     → `SELECT` and `VALUES` alongside tables, views, table-valued functions, schemas and
     databases; after a closed parenthesized table source (`FROM (SELECT …) `, grouped join `) `) →
     follow-up keywords (`AS`, `WHERE`, `JOIN`, …);
   - after `INSERT` (without `INTO`), `REFERENCES` and `DROP TABLE IF EXISTS` → tables and views;
     after `ALTER`/`DROP PROCEDURE` → user procedures; after `ALTER`/`DROP VIEW` → views;
     after `EXEC @rc =` → procedures;
   - in expressions of `SELECT`, `WHERE`, `ON`, `GROUP BY`, `HAVING`, `ORDER BY`, and of
     `UPDATE`/`DELETE` (including inside grouping parentheses and function arguments) → columns of
     the enclosing query's sources and the `UPDATE`/`DELETE` target's columns, plus the visible
     table aliases and source qualifiers (including derived tables, CTEs and unaliased tables)
     ranked after columns and variables and ahead of functions, schemas and keywords (exact alias
     matches rank first so typing `.` keeps the alias); inside a join's `ON`, only sources to its
     left in the same comma-separated join group; `APPLY` bodies and correlated subqueries also see
     outer visible aliases, while derived tables do not see sibling outer aliases;
   - in a column list → that table's columns only: `INSERT [INTO] t (`, `REFERENCES t (`,
     `CREATE INDEX … ON t (`, `INCLUDE (`, and `PRIMARY KEY`/`UNIQUE`/`FOREIGN KEY`/`INDEX ix`
     lists of the table being created (columns defined in the script) or altered;
   - at the start of an `UPDATE … SET` assignment → the target's columns and declared variables;
   - after `OUTPUT inserted.` / `deleted.` → the DML target's columns;
   - at a data-type position (`DECLARE @v`, procedure and function parameters, column
     definitions, `ALTER COLUMN`, `ADD`, `CAST(… AS`, `CONVERT(`) → system types and the
     database's user-defined types (table types only for variables and parameters); types outside
     `dbo` are inserted schema-qualified; `AS`, `TABLE` and `CURSOR` are offered where valid;
   - after `EXEC proc ` or a comma in its argument list → that procedure's parameters not yet
     named;
   - common table expressions → offered as table sources within their statement; `cte.` lists
     their columns from the column list or the select list (`*` expands to the source columns).
3. Filtering: as the user types, the list narrows to items **containing** the typed text †,
   prefix matches ranked first; the best match is selected.
4. Commit: Tab or Enter inserts the selected item; typing a non-identifier character (space,
   `,`, `(`, `.`, `;`) inserts it and then the character. Esc dismisses. Names needing quoting
   are inserted with brackets.
5. **Complete Word** (Ctrl+Space, Alt+Right): if exactly one item matches the typed prefix it is
   inserted directly; otherwise the list opens (documented).
6. Ctrl held while the list is open makes it translucent to see the text underneath †.

### Quick info (documented)
Hovering an identifier shows its declaration in a pale-yellow pop-up; for objects whose data type
IntelliSense does not support, the pop-up says the type is not supported. Hovering shows: `table Sales.Customer`,
`column Name(nvarchar(50), not null)`, `function DATEADD(...) RETURNS datetime`, variable type,
or the error message when hovering a squiggle.

TSDM details: the pop-up opens 500 ms after the pointer rests on an identifier (when *Show Quick Info
on hover* is on) or for the identifier at or just before the caret with Ctrl+K, Ctrl+I, and closes
on any key, a click, scrolling or moving off the identifier. It resolves the same names the
completion list offers: columns via aliases, table names and the statement's sources (including
`INSERT` column lists, `UPDATE … SET` and `OUTPUT inserted.`/`deleted.`, also inside `OUTPUT`
expressions; unqualified columns inside function arguments or parentheses use the enclosing query, a
correlated subquery also sees its outer queries, and a derived table does not see the sources beside
it; a table-valued function's result columns resolve from the catalog like a table's; a CTE, derived-table
or `APPLY` column that its first `SELECT` projects directly from a table, aliased or through `*`, shows that
column's type and nullability (an `APPLY` body also sees the sources to its left in its own comma-separated join
group, including for `q.*`; an explicit column list
matches the projection by position, with `*` expanded in source column order, catalog columns by
column id, `q.*` expanding only the source whose alias is `q` even in a self-join, and `*` over a derived table expanding its output columns), while a computed
column shows only its name;
a bare `ORDER BY` item that names a select-list alias resolves to that select item first, and after
`UNION`, `EXCEPT` or `INTERSECT`, or after a parenthesized query or operand, to the set result's column as the first operand projects it), tables,
views, synonyms,
procedures and functions with their parameter list (`procedure dbo.uspGetOrders(@CustomerId int)`,
`function dbo.fnTotal(@OrderId int) RETURNS decimal(10, 2)`), schemas, databases, and variables and
parameters with their declared type (`variable @n int`); objects created earlier in the script
use their script definition. Built-in function signatures arrive with parameter info (Q-34). The
dark theme uses a dark olive background † (OQ-048).

### Parameter info (documented)
Opens after typing `(` following a function name, or a space following a stored procedure name,
or with Ctrl+Shift+Space. Shows the full declaration with the next required parameter in bold;
the bold moves as parameters are typed; for a function nested inside another function's
arguments it shows the inner function and reverts to the outer one when the inner call is
complete; closes at `)` (functions) or Esc. Up/Down switch overloads (TSDM addition). Not
available for extended stored procedures and CLR user-defined types (documented).

TSDM details: with *Parameter information* on, typing `(` or `,` in a call, or a space after the
procedure name of an `EXEC`/`EXECUTE` (also `EXEC @rc =`), opens the tooltip; a space typed after an argument
or inside a comment does not, so a tooltip dismissed with Esc stays closed. A typed space first reads back only over the name and `EXEC` before the caret (delimited parts may hold doubled closing delimiters, as in `"p""q"`, or an opening bracket, as in `[p[q]`; a comment between `EXEC` and the name or between name parts, as in `EXEC dbo /* c */ .p`, is left to the full resolver), so a space elsewhere (after `SELECT`, in a large batch) never scans the batch. Ctrl+Shift+Space opens it regardless of that option.
An `EXEC` argument list ends at a semicolon or at the next statement keyword (`SELECT`, `WAITFOR`, `THROW`, `ENABLE TRIGGER`, …); such a word only ends it in statement position, so a procedure named `Send`, `Receive`, `Enable` or `Disable` (`EXEC dbo.Send `, `EXEC Enable `) is still a call. It sits above the caret line, aligned with the called name, follows the caret
(grouping parentheses, string literals and comments inside the call keep it open) and closes when the caret
leaves the call; while it follows the caret through an open call, only the text from the called name to the caret is tokenized (and objects defined earlier in the script are not parsed again) unless the text before the call changes. The bold follows the comma count; for a procedure, an argument written as `@name =` bolds
that parameter, and a variadic function (`CONCAT`, `COALESCE`) keeps its repeating last parameter bold.
Several overloads show an `n of m` counter, and the first overload that accepts the current argument is
shown unless Up/Down picked another. Built-in function signatures come from a shipped table
(`SqlVocabulary/function-signatures.json`, with a minimum or maximum engine version per overload where it differs, such as `DATEADD(datepart, number bigint, date)` from SQL Server 2025 and `number int` before it; with the engine version unknown the latest engine's overloads are shown; a
function that the versioned vocabulary first lists for a later engine, such as `DATETRUNC` on SQL Server 2022,
shows nothing on older engines; a return type that depends on the arguments states the documented rule, such as `CHARINDEX … RETURNS int, or bigint when expressionToSearch is (max)`, `ISNULL … RETURNS type of check_expression`, `DATEADD(datepart, number int, date) RETURNS type of date, or datetime when date is a string literal`, `CEILING … RETURNS int for tinyint, smallint or int; otherwise depends on the type of numeric_expression` or `LEFT … RETURNS varchar, or nvarchar when character_expression is Unicode`; a parameter whose accepted types a single SQL type cannot state names a rule the same way, such as `DATETRUNC(datepart, date (any date or time type, or a string literal)) RETURNS type of date, or datetime2(7) when date is a string literal` or `DATE_BUCKET(…, date (any date or time type), origin (same type as date))`; the table names the rule and its SQL tokens, and the wording comes from localized resources);
user and system functions and procedures use the catalog parameters, including functions and procedures
created earlier in the script. A procedure name may omit its schema (`EXEC Sales..p`); an unqualified one resolves as SQL Server does in a batch: the `sys` schema, the connected user's default schema (`SCHEMA_NAME()`, loaded with the catalog), then `dbo`. After `FROM`, `JOIN` or `APPLY` (including comma-separated table sources in a `FROM` clause) only a table-valued function opens it; a table
name followed by `(` is a table hint list. A name followed by `(` after `INSERT` (with or without `INTO`) or
after a DDL `ON` (`CREATE INDEX … ON t (`) or a common table expression name (`WITH c (`, `WITH c AS (…), d (`) is a column list, while a join or `MERGE` `ON` condition shows
function calls as usual. One Esc closes Parameter Info together with an open completion list or Quick Info tooltip.
Built-in functions missing from the shipped table show no Parameter Info.

### Syntax and reference errors
1. A background parser checks the script 500 ms after the last keystroke.
2. Syntax errors and unresolved object/column names are underlined and listed in the Error List
   with line and column.
3. **Objects defined in the script.** Tables and procedures created or altered earlier in the
   same script are offered even before the script runs (documented example: columns of a
   `CREATE TABLE` above a `SELECT` are listed). Columns of a `CREATE VIEW` are not available
   until the view exists (documented).
4. **Scope.** Inside the body of `CREATE FUNCTION` and other unsupported statements no
   IntelliSense is offered, even for statements that are supported elsewhere (documented
   example).
5. Supported statement coverage: the source lists the statements for which the reference
   provides IntelliSense: SELECT (all join types including APPLY, PIVOT/UNPIVOT), INSERT,
   UPDATE, DELETE, DECLARE @variable, SET @variable, EXECUTE, CREATE TABLE, CREATE VIEW,
   CREATE/ALTER PROCEDURE, USE. TSDM targets at least this set. Outside covered
   syntax, TSDM shows no squiggles rather than false errors.
6. Squiggles never block execution.

TSDM uses ScriptDom for syntax diagnostics, with the connected engine version, query
batch separator, and quoted identifier setting. The Error List combines live syntax
errors from open query editors. Search matches the description or file name. Turning
off underlines hides the marks and their hover messages while keeping the Error List
available. Turning off IntelliSense clears that editor's entries.

### Encrypted and inaccessible objects
Objects without VIEW DEFINITION appear by name only if visible in the catalog; no column lists.

## 8. Keyboard shortcuts
Ctrl+J List Members · Ctrl+Space / Alt+Right Complete Word · Ctrl+K, Ctrl+I Quick Info ·
Ctrl+Shift+Space Parameter Info · Ctrl+Shift+R Refresh Local Cache · Ctrl+B, Ctrl+I toggle ·
Ctrl+\, Ctrl+E Error List · Ctrl+Shift+F12 next error · in list: Up/Down/PageUp/PageDown, Tab or
Enter commit, Esc cancel.

## 9. SQL it runs
`UNSPECIFIED (OQ-022)`; TSDM design, on a **separate** background connection opened with the
editor's parameters so that it never blocks or interleaves with user batches:

```sql
SELECT name FROM sys.databases WHERE HAS_DBACCESS(name) = 1;
SELECT schema_id, name FROM sys.schemas;
SELECT object_id, schema_id, name, type FROM sys.all_objects
WHERE type IN ('U','V','P','FN','IF','TF','SN','S','PC','FS','FT','X');
SELECT object_id, column_id, name, user_type_id, max_length, precision, scale, is_nullable
FROM sys.all_columns;
SELECT object_id, parameter_id, name, user_type_id, max_length, is_output FROM sys.all_parameters;
SELECT user_type_id, schema_id, name, is_table_type FROM sys.types;
```
System objects are loaded once per engine version and shared.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] Typing `SELECT * FROM dbo.` in a connected editor opens a list of tables and views in schema dbo.
- [ ] Typing `c.` after `FROM dbo.Customers c` lists the columns of Customers.
- [ ] Tab inserts the highlighted item; Esc closes the list without inserting.
- [ ] Ctrl+Space with a unique prefix completes without showing a list.
- [ ] Hovering a column name shows its type and nullability.
- [ ] Typing `DATEADD(` shows the signature with the first parameter bold; typing a comma moves the bold to the second.
- [ ] A table created after the editor connected is underlined as unknown until Ctrl+Shift+R, after which the underline disappears and it appears in lists.
- [ ] Toggling IntelliSense Enabled off stops lists, tooltips and squiggles in that editor only.
- [ ] A syntax error is underlined in red and listed in the Error List; double-clicking the entry moves the caret to it.
- [ ] IntelliSense is inactive in SQLCMD mode and for scripts above the maximum size.
- [ ] After `CREATE TABLE t (a int, b int)` / `GO` / `SELECT ` in an unexecuted script, the completion list offers `a` and `b` for `t`.
- [ ] Typing `EXEC dbo.uspGetBillOfMaterials ` (with the space) shows the procedure's parameters.
- [ ] Metadata loading never delays typing or execution.
- [ ] A name containing a space is inserted bracket-quoted.
- [ ] `USE ` lists only databases.
- [ ] `SELECT | FROM dbo.Customers` and `WHERE `, `ON `, `GROUP BY `, `ORDER BY ` in that query list Customers' columns first.
- [ ] `INSERT INTO dbo.Customers (`, `UPDATE dbo.Customers SET ` and `OUTPUT inserted.` list only Customers' columns (and variables for SET).
- [ ] `DECLARE @x ` lists system and user-defined data types without other keywords.
- [ ] `EXEC dbo.uspGetOrders @` lists the procedure's parameters; `EXEC @rc = ` lists procedures.
- [ ] `ALTER PROCEDURE ` lists procedures and `ALTER VIEW ` lists views.
- [ ] After `WITH recent AS (SELECT OrderId FROM dbo.Orders)`, `FROM ` offers `recent` and `recent.` lists `OrderId`.

## 12. Dependencies
QE-001, QE-002, QE-005, OE-003 (icons), DLG-010.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/options.md` Languages ▸ Transact-SQL ▸ IntelliSense and General ▸ Statement Completion; `menus.md` M-EDIT-INTELLISENSE-QE.
- https://learn.microsoft.com/ssms/scripting/intellisense-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/configure-intellisense-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/complete-word-intellisense
- https://learn.microsoft.com/ssms/scripting/quick-info-intellisense
- https://learn.microsoft.com/ssms/scripting/parameter-info-intellisense
- https://learn.microsoft.com/ssms/scripting/transact-sql-syntax-supported-by-intellisense
- https://learn.microsoft.com/ssms/scripting/troubleshooting-intellisense
- https://learn.microsoft.com/ssms/f1-help/database-engine-query-editor-sql-server-management-studio
- https://learn.microsoft.com/ssms/release-notes-22 (IntelliSense settings location)
- Screenshot `research/screenshots/Intellisense.png` (completion list after `f.` with column icons).
