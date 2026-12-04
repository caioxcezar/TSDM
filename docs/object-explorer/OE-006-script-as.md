# OE-006 Script As

## 1. ID & name
`OE-006` Script `<object>` as

## 2. Purpose
Generates T-SQL for an existing object (create, alter, drop, and DML skeletons) and sends it to a
new query editor, a file or the clipboard. Also defines the shared **scripter** used by Modify,
New-object templates, DLG-009 and the Script button of task dialogs.

## 3. Phase / Priority
Phase 1. Priority: must for tables, views, procedures, functions, databases, logins, users,
schemas, indexes, keys. Should for remaining object types.

## 4. Layout
A two-level submenu on object context menus (OE-004), exactly as in the reference screenshot:

```
Script Table as ▸  CREATE To          ▸  New Query Editor Window
                   ALTER To           ▸  ───────────────────────
                   CREATE OR ALTER To ▸  File ...
                   DROP To            ▸  Clipboard
                   DROP And CREATE To ▸
                   ─────────────────
                   SELECT To          ▸
                   INSERT To          ▸
                   UPDATE To          ▸
                   DELETE To          ▸
                   ─────────────────
                   EXECUTE To         ▸
```

The reference's fourth target, `Agent Job ...`, is added by P2-013.

## 5. Controls

Menu label: `Script <Type> as` where `<Type>` is `Database`, `Table`, `View`,
`Stored Procedure`, `Function`, `Trigger`, `Index`, `Key`, `Constraint`, `Statistics`, `Synonym`,
`Login`, `User`, `Database Role`, `Server Role`, `Schema`, `Session`, `Sequence`, `Type`.

Availability matrix (✓ enabled, – shown disabled; the screenshot shows ALTER To and EXECUTE To
disabled for a table):

The submenu always lists ten rows in this order, with separators after DROP And CREATE To and
after DELETE To: CREATE To, ALTER To, CREATE OR ALTER To, DROP To, DROP And CREATE To, ---,
SELECT To, INSERT To, UPDATE To, DELETE To, ---, EXECUTE To. Rows that do not apply are
**disabled**, never removed (captured for database, table, view, procedure, scalar function and
login). ✓ = enabled, – = disabled:

| Object | CREATE | ALTER | CREATE OR ALTER | DROP | DROP And CREATE | SELECT | INSERT | UPDATE | DELETE | EXECUTE |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Database (C-DATABASE-SCRIPT) | ✓ | – | – | ✓ | ✓ | – | – | – | – | – |
| Table (C-TABLE-SCRIPT) | ✓ | – | – | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – |
| View (C-VIEW-SCRIPT) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – |
| Stored procedure (C-PROC-SCRIPT) | ✓ | ✓ | ✓ | ✓ | ✓ | – | – | – | – | ✓ |
| Scalar function (C-SCALAR-SCRIPT) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – | – | – | – |
| Table-valued function † | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – | – | – | – |
| Trigger † | ✓ | ✓ | ✓ | ✓ | ✓ | – | – | – | – | – |
| Login (C-LOGIN-SCRIPT) | ✓ | – | – | ✓ | ✓ | – | – | – | – | – |
| Index, key, constraint, statistics, synonym, sequence, type, schema, role, user, session, other † | ✓ | – | – | ✓ | ✓ | – | – | – | – | – |

Statistics that belong to an index have the whole `Script Statistic as` row disabled
(C-STATISTIC). System (shipped) objects: all items disabled except SELECT To and EXECUTE To †.
Rows marked † were not captured.

## 6. Menus & context menus
Section 4. Targets:

| Target | Behavior |
| --- | --- |
| New Query Editor Window | Opens a new editor connected to the same server (database context = the object's database), containing the script. The document is unsaved and **not** marked modified †. |
| File ... | Save dialog, default name `<schema>.<object>.<Type>.sql` †, filter `SQL Files (*.sql)`. Encoding UTF-8 with BOM †, line endings per QE-001. Overwrite confirmation by the file chooser. |
| Clipboard | Puts the script on the clipboard as plain text; the status bar shows `Script copied to clipboard` †. |
| Agent Job ... | Dropped until P2-013 (creates a job step with the script). |

Target labels as captured (C-DATABASE-SCRIPT-CREATE): `New Query Editor Window`, ---, `File ...`, `Clipboard`, `Agent Job ...` (note the space before each ellipsis); this is the only Object Explorer submenu with icons.

## 7. Behavior

Use SQL Server Management Objects (SMO) on Linux for supported object definitions, dependencies and scripting options. TSDM maps the selected object, options and output target, and supplies action templates where SMO lacks coverage. Replay scripts on the supported engines and compare catalog properties (ADR-0001).
1. Choosing a target starts scripting in the background; the application status bar shows
   `Scripting <object>...`. Scripts normally complete in under a second.
2. Options come from DLG-010 ▸ Object Explorer ▸ Scripting (documented list; defaults there).
   The most visible: Script USE `<database>` (true), Include descriptive headers (true), Schema
   qualify object names (true), Check for object existence (false), Script indexes (false), Script
   primary keys (true), Script CHECK constraints (true), Script foreign keys (true), Script defaults (true),
   Script triggers (false), Script permissions (false), Include collation (false), Include
   IDENTITY property (true), Generate SET ANSI PADDING commands (false), Match script settings to
   source (true). Captured defaults (O: SQL Server Object Explorer ▸ Scripting) correct two values
   the earlier draft had wrong: **Script indexes is false** and **Generate SET ANSI PADDING
   commands is false** by default.
   Each option is stored as a boolean `objectExplorer.scripting.<name>` key in `settings.json`
   (only non-default values are written) and maps to one SMO `ScriptingOptions` flag. The
   negatively named SMO flags are inverted: Include collation → `NoCollation`, Include IDENTITY
   property → `NoIdentities`, Script file groups → `NoFileGroup`, Script partition schemes →
   `NoTablePartitioningSchemes` and `NoIndexPartitioningSchemes`, Script view columns →
   `NoViewColumns`, Include enabling VarDecimal compression → `NoVardecimal`. Script USE
   `<database>` maps to `IncludeDatabaseContext` and Check for object existence to
   `IncludeIfNotExists`. Match script settings to source targets the source server's version,
   edition and engine type.
3. **Multi-object scripting** is available from OED (OE-008): the same menu acts on all selected
   objects of one type and concatenates their scripts in selection order, separated by `GO`.
4. Errors (object dropped meanwhile, no VIEW DEFINITION permission, encrypted module): error box
   "Script failed for `<Type>` '`<name>`'." plus the reason; nothing is opened or copied.
   Encrypted modules report "The text is encrypted."
5. **Modify** on modules (OE-004) = ALTER To ▸ New Query Editor Window.
6. The reference notes that the Modify/Edit commands can produce different text from Script As
   for the same options because they target in-place editing; in TSDM, Modify ignores the
   "Check for object existence" option and never emits DROP.
7. Scripts for a target engine other than the source are out of scope: "Match script settings
   to source" is fixed to true and the version/edition/type options are not offered †.

## 8. Keyboard shortcuts
None of its own. The menu is reachable with Shift+F10 and arrow keys.

## 9. SQL it runs

### Equivalence rule
Decision (16 Nov 2026): generated scripts must be **equivalent** to the reference's, not
byte-identical. "Equivalent" means: running the script against an empty database on the same
engine version produces an object whose catalog metadata (`sys.*` rows for the object, its
columns, constraints, indexes, permissions and extended properties, as selected by the options)
matches the original. Formatting, comment wording, the order of independent statements and
default-valued clauses may differ. The shapes below are TSDM's own and serve as the reference
output for TSDM's tests.

### Metadata read
The reference generates scripts through its management object library; the catalog sources
below are TSDM's design. All views exist on the minimum engine, 14.x.

| Object | Source |
| --- | --- |
| Modules (view, procedure, function, trigger) | `sys.sql_modules.definition` (original text, including comments), plus `uses_ansi_nulls`, `uses_quoted_identifier` |
| Table | `sys.tables`, `sys.columns`, `sys.types`, `sys.identity_columns`, `sys.computed_columns`, `sys.default_constraints`, `sys.check_constraints`, `sys.key_constraints`, `sys.indexes`, `sys.index_columns`, `sys.foreign_keys`, `sys.foreign_key_columns`, `sys.data_spaces`, `sys.partitions` (compression), `sys.extended_properties` |
| Database | `sys.databases`, `sys.master_files`, `sys.filegroups` |
| Login | `sys.server_principals`, `sys.sql_logins` |
| User / role / schema | `sys.database_principals`, `sys.schemas`, `sys.database_role_members` |
| Index / key / constraint / statistics | SMO collections on the parent table or view. Primary and unique keys resolve through SMO indexes, and default constraints through the parent table's columns. Index and optimizer statistics are excluded from standalone scripts by SMO. |
| Synonym / sequence / user-defined type | SMO database collections, keyed by schema and name. Type lookup covers alias, table and CLR types. Referenced objects and assemblies are replay prerequisites when dependency scripting is off. |
| Extended Events session | SMO's XEStore uses server-scoped metadata. Scripts include the session definition, events and targets. The USE option selects `master`. The session's current running state is outside the definition. |
| Permissions (optional) | `sys.database_permissions`, `sys.server_permissions` |

### Shape of generated scripts
All identifiers are bracket-quoted with `]` doubled. `GO` separates batches.

**Header and context** (when the options are on):
```sql
USE [Sales]
GO

/****** Object:  Table [dbo].[ErrorLog]    Script Date: 15/11/2026 14:02:11 ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
```
SMO writes the header comment when Include descriptive headers is on, in its "object, type,
script date" form, and the date follows SMO's formatting. With Delimit individual statements on,
each batch is followed by a line holding the batch separator (QE-008, default `GO`); with it off,
batches are separated only by a blank line.

Include scripting parameters header independently adds a comment describing the scripting
options used. For Extended Events sessions it lists the USE, existence check, batch delimiter
and descriptive header options before the first session statement, after the optional USE batch.

**Table — CREATE To**
```sql
CREATE TABLE [dbo].[ErrorLog](
	[ErrorLogID] [int] IDENTITY(1,1) NOT NULL,
	[ErrorTime] [datetime] NOT NULL,
	[UserName] [sysname] NOT NULL,
	[ErrorMessage] [nvarchar](4000) NOT NULL,
 CONSTRAINT [PK_ErrorLog_ErrorLogID] PRIMARY KEY CLUSTERED
(
	[ErrorLogID] ASC
)WITH (PAD_INDEX = OFF, STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON) ON [PRIMARY]
) ON [PRIMARY]
GO

ALTER TABLE [dbo].[ErrorLog] ADD  CONSTRAINT [DF_ErrorLog_ErrorTime]  DEFAULT (getdate()) FOR [ErrorTime]
GO
```
Then, per option: non-key indexes (`CREATE [UNIQUE] [NONCLUSTERED] INDEX …`), foreign keys
(`ALTER TABLE … WITH CHECK ADD CONSTRAINT … FOREIGN KEY … REFERENCES …` followed by
`ALTER TABLE … CHECK CONSTRAINT …`), check constraints, triggers, extended properties
(`EXEC sys.sp_addextendedproperty …`).

**DROP To**
```sql
/****** Object:  Table [dbo].[ErrorLog] ******/
IF  EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[ErrorLog]') AND type in (N'U'))
DROP TABLE [dbo].[ErrorLog]
GO
```
Because the minimum engine is 14.x, the compact `DROP TABLE IF EXISTS [dbo].[ErrorLog]` form is
used when "Check for object existence" is on; with the option off, a bare `DROP TABLE`.

**DROP And CREATE To** = DROP script, then CREATE script.

**ALTER To (modules)**: the stored definition with its leading `CREATE` keyword replaced by
`ALTER`, preserving all original formatting and comments. If the stored text's object name
differs from the catalog name (after `sp_rename`), the name in the text is left as-is and a
comment line warns about the mismatch.

**SELECT To**
```sql
SELECT [ErrorLogID]
      ,[ErrorTime]
      ,[UserName]
      ,[ErrorMessage]
  FROM [dbo].[ErrorLog]
GO
```

**INSERT To** (identity, computed and rowversion columns omitted)
```sql
INSERT INTO [dbo].[ErrorLog]
           ([ErrorTime]
           ,[UserName]
           ,[ErrorMessage])
     VALUES
           (<ErrorTime, datetime,>
           ,<UserName, sysname,>
           ,<ErrorMessage, nvarchar(4000),>)
GO
```

**UPDATE To**
```sql
UPDATE [dbo].[ErrorLog]
   SET [ErrorTime] = <ErrorTime, datetime,>
      ,[UserName] = <UserName, sysname,>
 WHERE <Search Conditions,,>
GO
```

**DELETE To**
```sql
DELETE FROM [dbo].[ErrorLog]
      WHERE <Search Conditions,,>
GO
```

**EXECUTE To (procedure)**
```sql
DECLARE @RC int
DECLARE @StartProductID int
DECLARE @CheckDate datetime

-- TODO: Set parameter values here.

EXECUTE @RC = [dbo].[uspGetBillOfMaterials]
   @StartProductID
  ,@CheckDate
GO
```

**Database — CREATE To**: `CREATE DATABASE [name] ON PRIMARY (NAME, FILENAME, SIZE, MAXSIZE,
FILEGROWTH) LOG ON (…)`, then one `ALTER DATABASE [name] SET <option>` per database option. The
source states this script contains only the database and its configuration options, not its
objects.

**Login — CREATE To**: `CREATE LOGIN [name] WITH PASSWORD=N'<random placeholder>',
DEFAULT_DATABASE=[…], CHECK_EXPIRATION=…, CHECK_POLICY=…` preceded by a comment that the
password was replaced and the login is scripted disabled (`ALTER LOGIN [name] DISABLE`).

**New object templates** (OE-004 "New `<Type>`..."): static CREATE templates stored with TSDM,
written from scratch, using `<Name, sysname, default>` placeholders.

## 10. Linux adaptation
- File target uses the native file chooser; default folder = last used, initially
  `~/Documents`.
- Clipboard target uses the desktop clipboard (not the X11 primary selection).

## 11. Acceptance criteria
- [ ] A table's Script Table as menu lists CREATE To, ALTER To (disabled), CREATE OR ALTER To (disabled), DROP To, DROP And CREATE To, ---, SELECT To, INSERT To, UPDATE To, DELETE To, ---, EXECUTE To (disabled).
- [ ] Each enabled entry offers New Query Editor Window, File ..., Clipboard.
- [ ] CREATE To ▸ New Query Editor Window opens a connected editor whose text starts with `USE [<db>]` / `GO` and contains a `CREATE TABLE` statement that recreates the table when run on an empty database (columns, types, nullability, identity, primary key, defaults).
- [ ] Equivalence test: for a fixture database, scripting every table, view, procedure and function with CREATE To, running the script on an empty database, and comparing catalog metadata shows no differences.
- [ ] DROP And CREATE To contains the DROP statement before the CREATE statement.
- [ ] ALTER To on a stored procedure yields the original body, comments intact, starting with `ALTER PROCEDURE`.
- [ ] SELECT To lists every column, one per line, bracket-quoted.
- [ ] INSERT To omits identity and computed columns.
- [ ] EXECUTE To on a procedure with two parameters declares both and passes them.
- [ ] Clipboard target leaves the script on the clipboard and opens no window.
- [ ] File target writes a `.sql` file with the same content.
- [ ] Turning off "Script USE <database>" removes the USE batch.
- [ ] Scripting an encrypted procedure shows the "text is encrypted" error and opens nothing.
- [ ] An object name containing `]` is scripted with the bracket doubled.

## 12. Dependencies
OE-004, QE-001, DLG-010. Used by OE-008, DLG-002, DLG-009.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/context-menus.md` C-DATABASE-SCRIPT, C-DATABASE-SCRIPT-CREATE, C-TABLE-SCRIPT, C-VIEW-SCRIPT, C-PROC-SCRIPT, C-SCALAR-SCRIPT, C-LOGIN-SCRIPT, C-STATISTIC; `options.md` SQL Server Object Explorer ▸ Scripting (defaults).
- https://learn.microsoft.com/ssms/scripting/generate-scripts-sql-server-management-studio
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (screenshot `scripttable.png`; database, table, procedure, session examples)
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-scripting
- https://learn.microsoft.com/ssms/scripting/database-engine-scripting
