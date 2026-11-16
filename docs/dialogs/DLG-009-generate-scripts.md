# DLG-009 Generate Scripts wizard

## 1. ID & name
`DLG-009` Generate Scripts wizard

## 2. Purpose
Scripts a whole database or selected objects (schema and optionally data) to a file, one file per
object, the clipboard or a new query window, with a large set of scripting options.

## 3. Phase / Priority
Phase 1. Priority: must for Choose Objects, the three script targets and schema scripting with
the General options; should for data scripting and Table/View options; could for Save Report and
"Save as notebook".

## 4. Layout
Wizard frame (DLG-002 §4.2), title `Generate Scripts`. Steps in the left list, in order
(from the reference screenshots): **Introduction**, **Choose Objects**, **Set Scripting
Options**, **Summary**, **Save Scripts**.

### Introduction
```
| Generate scripts for database objects.                                   |
| This wizard generates scripts for database objects. The steps are:       |
|   • Select database objects.                                             |
|   • Specify scripting or publishing options.                             |
|   • Review your selections.                                              |
|   • Generate script and save or publish it.                              |
| [ ] Do not show this page again.                                         |
```
(Wording is TSDM's own summary of four steps.)

### Choose Objects
```
| Select the database objects to script.                                   |
| ( ) Script entire database and all database objects                      |
| (•) Select specific database objects                                     |
| +----------------------------------------------------------------------+ |
| | ⊞ [x] Tables                                                         | |
| | ⊞ [ ] Views                                                          | |
| | ⊟ [■] Stored Procedures                                              | |
| |      [x] dbo.uspGetBillOfMaterials                                   | |
| |      [ ] dbo.uspLogError                                             | |
| | ⊞ [ ] User-Defined Functions                                         | |
| | ⊞ [ ] User-Defined Data Types                                        | |
| | ⊞ [ ] DDL Triggers                                                   | |
| | ⊞ [ ] Xml Schema Collections                                         | |
| | ⊞ [ ] Schemas                                                        | |
| | ⊞ [ ] FullText Catalogs                                              | |
| +----------------------------------------------------------------------+ |
| [ Select All ] [ Deselect All ]                                          |
```

### Set Scripting Options
```
| Specify how scripts should be saved.                                     |
| +----------------------------------------------------------------------+ |
| | (•) Save as script file                              [ Advanced ]    | |
| |       Files to generate:  (•) Single script file                     | |
| |                           ( ) One script file per object             | |
| |       File name: [~/Documents/script.sql               ] [...]       | |
| |       [x] Overwrite existing file                                    | |
| |       Save as:           (•) Unicode text   ( ) ANSI text            | |
| | ( ) Save to clipboard                                                | |
| | ( ) Open in new query window                                         | |
| +----------------------------------------------------------------------+ |
```
The reference lists a first option "Save as notebook" (a notebook file for a companion tool);
TSDM omits it, because notebooks belong to a separate tool (out of scope).

### Advanced Scripting Options (modal sub-dialog, from the screenshot)
```
+-- Advanced Scripting Options ------------------------------- [X] +
| Options                                                         |
| [▤][A↓]                                                         |
| ⊟ General                                                       |
|     ANSI Padding                     | False                    |
|     Append to File                   | False                    |
|     ...                                                         |
| ⊟ Table/View Options                                            |
|     Script Change Tracking           | False                    |
|     ...                                                         |
|-----------------------------------------------------------------|
| ANSI Padding                                                    |
| Generates ANSI padding statements.                              |
|                                             [ OK ] [ Cancel ]   |
+-----------------------------------------------------------------+
```

### Summary
Tree, expandable: `Source Database: <name>`; `Options` ▸ `Target Location` ▸ file path /
Clipboard / New Query Window; `General` ▸ changed options; `Table/View Options`;
`Objects` ▸ by type ▸ object names (or "All objects").

### Save Scripts
Execution page (DLG-002 §7.11): grid `Action | Result`, rows `Getting the list of objects from
'<db>'.`, `Preparing <schema.object>` per object, `Save to file` / `Save to clipboard` / `Save
to new query window`; buttons `Save Report`, `Finish`.

## 5. Controls

### Choose Objects
| Control | Type | Default | Behavior |
| --- | --- | --- | --- |
| Script entire database and all database objects | radio | selected | Scripts everything including the `CREATE DATABASE` statement. Disables the tree. |
| Select specific database objects | radio | — | Enables the tree. Preselected when the wizard was started with objects selected in OED †. |
| Object tree | tri-state check tree | all unchecked | Top level = object types that have at least one object: Tables, Views, Stored Procedures, User-Defined Functions, User-Defined Data Types, User-Defined Table Types, DDL Triggers, Xml Schema Collections, Schemas, Sequences †, Synonyms †, Users, Database Roles, Application Roles, FullText Catalogs (list only). Children = `schema.name` sorted. Checking a type checks all children. |
| Select All / Deselect All | buttons | — | Next is disabled until at least one object is checked (documented). |

### Set Scripting Options
| Control | Type | Default | Enabled when |
| --- | --- | --- | --- |
| Save as script file | radio | selected | — |
| Single script file / One script file per object | radios | Single | file target |
| File name / Directory name | text + `[...]` | `<Documents>/script.sql` | file target. Label becomes `Directory name:` for one-file-per-object; files are named `<schema>.<object>.<Type>.sql`. |
| Overwrite existing file | check | on | file target |
| Unicode text / ANSI text | radios | Unicode | file target. Unicode = UTF-16 LE with BOM; ANSI = Windows-1252 †. TSDM adds a third radio `UTF-8 text` † and makes it the default. |
| Save to clipboard | radio | — | — |
| Open in new query window | radio | — | — |
| Advanced | button | — | always |

### Advanced Scripting Options (documented names; defaults from the source text, "entire/specific" where they differ)
**General**

| Option | Values | Default |
| --- | --- | --- |
| ANSI Padding | True/False | False |
| Append to File | True/False | False |
| Check for object existence | True/False | False |
| Continue scripting on Error | True/False | False |
| Convert UDDTs to Base Types | True/False | False |
| Generate Script for Dependent Objects | True/False | True (entire) / False (specific) |
| Include Descriptive Headers | True/False | False |
| Include Scripting Parameters Header | True/False | False |
| Include system constraint names | True/False | False |
| Include unsupported statements | True/False | False |
| Schema qualify object names | True/False | True |
| Script Bindings | True/False | False |
| Script Collation | True/False | False |
| Script Defaults | True/False | True |
| Script DROP and CREATE | Script CREATE / Script DROP / Script DROP and CREATE | Script CREATE |
| Script Extended Properties | True/False | True |
| Script for Server Version | engine versions | source server's version |
| Script for the database engine edition | editions | source's |
| Script for the database engine type | Stand-alone instance / cloud database | source's |
| Script Logins | True/False | False |
| Script Object-Level Permissions | True/False | False |
| Script Owner | True/False | False |
| Script Statistics | Do not script statistics / Script statistics / Script statistics and histograms | Do not script statistics |
| Script USE DATABASE | True/False | True |
| Types of data to script | Schema only / Data only / Schema and data | Schema only |

**Table/View Options**

| Option | Default |
| --- | --- |
| Script Change Tracking | False |
| Script Check Constraints | True |
| Script Data Compression Options | False |
| Script Foreign Keys | True |
| Script Full-Text Indexes | False |
| Script Indexes | True (entire) / False (specific) |
| Script Primary Keys | True |
| Script Triggers | False |
| Script Unique Keys | True |

In TSDM the three "Script for …" target rows are shown read-only (fixed to the source), per
OE-006 §7.7. Initial values of the other rows come from DLG-010 ▸ Object Explorer ▸ Scripting.

## 6. Menus & context menus
None beyond the property grid menu.

## 7. Behavior
1. Start: database ▸ Tasks ▸ Generate Scripts... (documented path). Minimum permission noted by
   the source: membership in `db_ddladmin` on the database.
2. Introduction is skipped when "Do not show this page again" was checked earlier.
3. Choose Objects loads the object lists asynchronously per type on expansion.
4. Summary → **Next** starts generation (documented: "To begin generating scripts, select
   Next"); the wizard moves to Save Scripts and Previous/Next become disabled.
5. **Ordering.** Objects are scripted in dependency order (schemas, types, tables, then views/
   functions/procedures by dependency, then foreign keys and triggers at the end) so the output
   runs top to bottom on an empty database.
6. **Dependent objects** option on: objects required by the selection are added.
7. **Data** ("Schema and data"/"Data only"): one `INSERT` per row, batched with `GO` every 100
   rows †, wrapped by `SET IDENTITY_INSERT … ON/OFF` for identity tables; binary as `0x…`;
   dates as ISO strings with CAST; N-prefixed Unicode strings. The source warns this is
   unsuitable for large databases; TSDM streams rows to the target and, for clipboard/new-window
   targets, refuses above 50 MB of script with a message to use a file target †.
8. **Errors.** With "Continue scripting on Error" False the run stops at the first failing
   object (row `Error`, link opens the error box); True continues and marks failed rows.
9. **Cancel** during generation stops after the current object; partial files remain and the
   result grid shows `Stopped` †.
10. **Targets.** Single file: written once at the end (or appended when Append to File = True).
    Per object: one file each in the directory. Clipboard: whole script as text. New query
    window: a new editor connected to the same server (the source: if none is open a new one is
    opened as the target).
11. **Finish** closes. `Save Report` writes the action grid.
12. Advanced option choices made here are not persisted (documented: "aren't remembered");
    change the defaults in DLG-010.
13. Encrypted modules are skipped with a row-level error (the source notes some object kinds
    are published without encryption; TSDM cannot recover encrypted text).

## 8. Keyboard shortcuts
Alt+N Next · Alt+P Previous · Alt+F Finish · Esc Cancel · Space toggles a tree check box ·
`*` expands all under a tree node.

## 9. SQL it runs
- Object lists: `sys.objects`, `sys.schemas`, `sys.types`, `sys.table_types`, `sys.triggers`
  (database-level), `sys.xml_schema_collections`, `sys.fulltext_catalogs`,
  `sys.database_principals`, `sys.sequences`, `sys.synonyms`.
- Dependency ordering: `sys.sql_expression_dependencies`, `sys.foreign_keys`.
- Object scripts: OE-006 §9.
- Data: `SELECT <columns> FROM [s].[t]` streamed; generated lines:
```sql
SET IDENTITY_INSERT [dbo].[Customers] ON
GO
INSERT [dbo].[Customers] ([CustomerId], [Name], [CreatedAt]) VALUES (1, N'Orlando', CAST(N'2024-03-14T09:12:00.0000000' AS DateTime2))
GO
SET IDENTITY_INSERT [dbo].[Customers] OFF
GO
```

## 10. Linux adaptation
- Default file location `~/Documents/script.sql` (XDG documents directory).
- Default encoding UTF-8; "ANSI text" kept for compatibility.
- Line endings: CR LF † in generated files for compatibility with the engine's own tooling;
  option in DLG-010 to use LF.

## 11. Acceptance criteria
- [ ] Database ▸ Tasks ▸ Generate Scripts... opens the wizard with steps Introduction, Choose Objects, Set Scripting Options, Summary, Save Scripts.
- [ ] "Do not show this page again" makes later runs start at Choose Objects.
- [ ] With "Select specific database objects" and nothing checked, Next is disabled.
- [ ] Checking Tables checks every table; unchecking one makes the parent tri-state.
- [ ] Set Scripting Options offers Save as script file (single / per object), Save to clipboard, Open in new query window, and an Advanced button.
- [ ] Advanced shows the General and Table/View Options categories with the documented option names and defaults.
- [ ] Summary lists the source database, target and selected objects; Next from Summary starts generation.
- [ ] Save Scripts shows one row per action with a result; Finish closes the wizard.
- [ ] Scripting the entire database to a new query window yields a script that recreates all tables, views and procedures when run against an empty database.
- [ ] "Types of data to script = Schema and data" adds INSERT statements with identity handling.
- [ ] "One script file per object" creates one `.sql` file per object in the chosen directory.
- [ ] An object that fails to script is reported in the grid; with Continue scripting on Error = True the rest is still generated.
- [ ] No "Save as notebook" option is shown.

## 12. Dependencies
DLG-002, OE-006 (scripter), SH-008 (property grid), DLG-010, QE-001.

## 13. Sources
- https://learn.microsoft.com/ssms/scripting/generate-and-publish-scripts-wizard (screenshots `intro.png`, `script-all.png`, `script-specific-objects.png`, `save.png`, `advanced.png`, `summary.png`, `save-scripts-finish.png`)
- https://learn.microsoft.com/ssms/scripting/generate-scripts-sql-server-management-studio
- https://learn.microsoft.com/ssms/scripting/objects-supported-by-the-generate-scripts-wizard
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms
- https://learn.microsoft.com/ssms/menu-help/options-sql-server-object-explorer-scripting
