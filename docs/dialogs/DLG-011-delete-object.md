# DLG-011 Delete Object

## 1. ID & name
`DLG-011` Delete Object dialog

## 2. Purpose
Confirms and executes dropping one or more objects (database, table, view, procedure, login,
…) chosen in Object Explorer or Object Explorer Details.

## 3. Phase / Priority
Phase 1. Priority: must.

## 4. Layout
Task dialog (DLG-002) with a single page **General**, title `Delete Object`, default 700×450.

```
+-- Delete Object ------------------------------------------------ [_][□][X] +
| Select a page  | [📜 Script ▾] [❓ Help]                                    |
| 🔧 General     | Object to be deleted                                       |
|                | +-------------+----------+-------+--------+---------+     |
|                | | Object Name | Obj. Type| Owner | Status | Message |     |
|                | +-------------+----------+-------+--------+---------+     |
|                | | Customers   | Table    | dbo   |        |         |     |
|                | | Orders      | Table    | dbo   |        |         |     |
|                | +-------------+----------+-------+--------+---------+     |
| Connection     |                                                            |
|  ...           | [ ] Delete backup and restore history information for      |
| Progress       |     databases                                              |
|  ✔ Ready       | [ ] Close existing connections                             |
|                |                                    [ Show Dependencies... ]|
+----------------+------------------------------------------------------------+
|                                                        [  OK  ] [ Cancel ]  |
+-----------------------------------------------------------------------------+
```

## 5. Controls

| Control | Type | Label | Default | Visible/enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Object grid | read-only grid | `Object to be deleted` | objects passed in | always | Columns (documented: names, types, owners, status, messages): Object Name, Object Type, Owner, Status, Message. Status fills during execution: `In progress`, `Success`, `Error`; Message holds the error text (link opens the error box). |
| Delete backup and restore history information for databases | check | same | on † | only when a database is being deleted | Removes that database's history from `msdb`. |
| Close existing connections | check | same | off | only for databases | Terminates sessions using the database before the drop. |
| Show Dependencies... | button | same | — | one row selected and the type supports dependencies | Opens the Dependencies dialog (OE-004 §6.12), read-only. For other types the button is absent (documented). |
| OK | button | `OK` | — | at least one row not yet `Success` | Executes. |
| Cancel | button | `Cancel` | — | always | |

## 6. Menus & context menus
Script menu (DLG-002) produces the DROP statements.

## 7. Behavior
1. Opened by Delete (menu or Del key) on a deletable node, or on a multi-selection in OED.
2. Nothing is dropped until OK.
3. OK processes rows top to bottom, one statement per object, each autocommitted. Status is
   updated per row.
4. If every row succeeds the dialog closes and the parent folder(s) refresh. If any row fails,
   the dialog stays open showing per-row status and messages; OK retries the failed rows.
5. Dropping a database with active connections and "Close existing connections" off fails with
   the server's "database is currently in use" error in the Message column.
6. Deleting the database that query editors are using: those editors keep their sessions (the
   server kills them when connections are closed); their next execution reports the lost
   context.
7. System objects cannot reach this dialog (Delete is absent from their menus).
8. No undo. The dialog itself is the confirmation; there is no additional "are you sure".

## 8. Keyboard shortcuts
Del in the tree opens the dialog; Enter = OK; Esc = Cancel.

## 9. SQL it runs
| Object | Statement |
| --- | --- |
| Database | `EXEC msdb.dbo.sp_delete_database_backuphistory @database_name = N'<db>'` (if checked); `ALTER DATABASE [<db>] SET SINGLE_USER WITH ROLLBACK IMMEDIATE` (if Close existing connections); `DROP DATABASE [<db>]` — run from `master` |
| Table / View / Procedure / Function / Synonym / Sequence / Type | `DROP TABLE | VIEW | PROCEDURE | FUNCTION | SYNONYM | SEQUENCE | TYPE [<schema>].[<name>]` in the object's database |
| Trigger | `DROP TRIGGER [<schema>].[<name>]` (DML) / `DROP TRIGGER [<name>] ON DATABASE` |
| Index | `DROP INDEX [<ix>] ON [<schema>].[<table>]` |
| Key / constraint | `ALTER TABLE [<schema>].[<table>] DROP CONSTRAINT [<name>]` |
| Column | `ALTER TABLE [<schema>].[<table>] DROP COLUMN [<name>]` |
| Statistics | `DROP STATISTICS [<schema>].[<table>].[<name>]` |
| User / role / schema | `DROP USER | ROLE | APPLICATION ROLE | SCHEMA [<name>]` |
| Login / server role | `DROP LOGIN | SERVER ROLE [<name>]` |
| XEvent session | `DROP EVENT SESSION [<name>] ON SERVER` |

The source notes that deleting a database is equivalent to `DROP DATABASE`.

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] Delete on a table opens `Delete Object` listing the table with its type and owner.
- [ ] Cancel drops nothing.
- [ ] OK drops the table, closes the dialog and the Tables folder no longer shows it.
- [ ] Deleting three tables from Object Explorer Details lists three rows and drops all three.
- [ ] If one of several drops fails (foreign key reference), that row shows Error with the server message and the others show Success; the dialog stays open.
- [ ] For a database, the two database-only check boxes are visible; for a table they are not.
- [ ] "Close existing connections" allows dropping a database that has other sessions.
- [ ] Show Dependencies opens the dependencies view for the selected row.
- [ ] Script ▸ New Query Window yields the DROP statements without executing them.

## 12. Dependencies
DLG-002, OE-004, OE-008.

## 13. Sources
- https://learn.microsoft.com/ssms/object/delete-objects
- https://learn.microsoft.com/ssms/object/object-dependencies
- https://learn.microsoft.com/ssms/object/object-explorer-details-pane (multi-object delete)
