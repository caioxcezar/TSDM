# OE-005 Object Explorer filter

## 1. ID & name
`OE-005` Object Explorer filter (Filter Settings)

## 2. Purpose
Reduces the children of a folder to those matching criteria on name, schema, owner and creation
date, so large databases stay navigable.

## 3. Phase / Priority
Phase 1. Priority: must for Name and Schema with `Contains`; should for the other operators and
properties.

## 4. Layout
Modal dialog "Filter Settings", 560×360, resizable.

```
+-- Filter Settings ---------------------------------------------- [X] +
| Server:    srv01                                                     |
| Database:  Sales                                                     |
| Filter Criteria:                                                     |
| +------------------+--------------+--------------------------------+ |
| | Property         | Operator     | Value                          | |
| +------------------+--------------+--------------------------------+ |
| | Name             | Contains   ▾ | [Cust                        ] | |
| | Schema           | Contains   ▾ | [                            ] | |
| | Owner            | Equals     ▾ | [                            ] | |
| | Durability Type  | Equals     ▾ | [                          ▾] | |
| | Is Memory Optim..| Equals     ▾ | [                          ▾] | |
| | Creation Date    | Equals     ▾ | [                          📅] | |
| +------------------+--------------+--------------------------------+ |
| +------------------------------------------------------------------+ |
| | Include or exclude objects based on the name or part of a name.  | |  description of selected row
| +------------------------------------------------------------------+ |
| [ Clear Filter ]                           [ OK ] [ Cancel ] [ Help ]|
+----------------------------------------------------------------------+
```

The reference screenshot of this dialog (tutorial, Tables folder) shows exactly this structure:
Server and Database labels, a three-column grid with the rows Name, Schema, Owner, Durability
Type, Is Memory Optimized, Creation Date, default operators `Contains` for Name and Schema and
`Equals` for the others, a pale description pane under the grid, and the buttons Clear Filter,
OK, Cancel, Help. The folder then reads `Tables (filtered)`. The operator and value lists were
captured on 2026-11-19 (D-FILTER-TABLES).

## 5. Controls

| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Server | read-only label | `Server:` | node's server | — | |
| Database | read-only label | `Database:` | node's database, blank for server-level folders | — | |
| Criteria grid | 3-column grid (`Property`, `Operator`, `Value`), one row per property | `Filter Criteria:` | all values empty | — | Rows depend on folder type (table below). |
| Description pane | read-only text, 2 lines | — | text for the selected row | — | One sentence explaining the selected property, in TSDM's own wording. |
| Operator cell | drop-down | — | per row | always | Name, Schema: `Equals`, `Contains`, `Does not contain`. Owner, Durability Type: `Equals`, `Does not equal`. Boolean (Is Memory Optimized): `Equals` only. Date: `Equals`, `Less than`, `Less than or equal`, `Greater than`, `Greater than or equal`, `Between`, `Not between`. |
| Value cell | text box / date picker / list | — | empty | always | Durability Type list: blank, `SchemaOnly`, `SchemaAndData`. Boolean list: blank, `False`, `True`. `Between` and `Not between` show two date editors separated by "and". Empty value = criterion ignored. |
| Clear Filter | button | `Clear Filter` | — | any value set | Empties every value and resets operators. |
| OK | default button | `OK` | — | always | Applies and closes. |
| Cancel | button | `Cancel` | — | always | |
| Help | button | `Help` | — | always | |

Rows per folder type:

| Folder | Name | Schema | Owner | Creation Date | Other |
| --- | --- | --- | --- | --- | --- |
| Tables, Views, Stored Procedures, Functions, Synonyms, Sequences, User-Defined Table Types | ✓ | ✓ | ✓ | ✓ | Tables: `Durability Type`, `Is Memory Optimized` (shown in the screenshot; `could`, not yet implemented) |
| User-Defined Data Types | ✓ | ✓ | ✓ | | `sys.types` has no creation date |
| Databases | ✓ | | ✓ | ✓ | |
| Users, Roles | ✓ | | ✓ † | ✓ | |
| Schemas | ✓ | | ✓ | | `sys.schemas` has no creation date |
| Logins | ✓ | | | ✓ | |
| System Tables / System Views / System Stored Procedures | ✓ | ✓ | | | |

Folders not listed do not support filtering; the Filter toolbar button and menu are disabled.

Creation Date compares whole days in the server's local time: `Equals d` matches any time on `d`,
`Less than or equal d` and `Greater than d` treat all of `d` as one unit, and `Between a and b`
includes both days (the two dates may be entered in either order). `Not between` is the
complement of `Between`. Date values use the `yyyy-MM-dd` format; a date typed in the current
culture's format is also accepted. Owner `Does not equal` keeps objects whose owner cannot be
resolved.

## 6. Menus & context menus
Folder context menu ▸ **Filter ▸**:
1. `Remove Filter` — enabled only when the folder has an active filter.
2. `Filter Settings` — opens this dialog.

Toolbar: the Filter button (OE-001) opens the dialog for the selected folder. OED has its own
Filter button with the same dialog (OE-008).

## 7. Behavior
1. Opening the dialog pre-fills the folder's current filter.
2. OK with at least one value: the folder reloads from the server with the criteria in the
   `WHERE` clause; the node text becomes `<name> (filtered)` and its icon gets the funnel badge.
3. OK with no values is the same as Remove Filter.
4. Remove Filter reloads the folder unfiltered and restores text and icon.
5. Criteria combine with AND.
6. Text comparison is case-insensitive † and literal: `%`, `_` and `[` typed by the user are
   escaped, not treated as wildcards †.
7. Filters are per folder node instance and live for the session; they are not saved to disk
   and are lost on disconnect (observed: after reconnecting, the node read `Tables` again).
   While the filtered folder loads, the node reads `<name> (filtered) (expanding...)`. Fixed
   subfolders (System Tables, FileTables, …) stay visible under a filtered folder.
8. A filter on a parent does not cascade to children.
9. If the folder load had been stopped (OE-001), applying a filter triggers a full reload.
10. Zero matches: the folder expands to nothing; text still shows `(filtered)` so the user knows
    why it is empty.
11. Invalid date input, including a `Between` / `Not between` with one date missing, is rejected
    on OK with the cell highlighted and the message "Enter a valid date." in the description pane;
    the dialog stays open.

## 8. Keyboard shortcuts
Enter = OK, Esc = Cancel, Tab moves across cells, F4/Alt+Down opens an operator list.

## 9. SQL it runs
The folder query from OE-002 §9 with added predicates, parameterized:

```sql
-- Tables: Name contains 'Cust', Schema equals 'Sales', created on or after a date
SELECT s.name, t.name, t.object_id, t.create_date
FROM sys.tables AS t
JOIN sys.schemas AS s ON s.schema_id = t.schema_id
WHERE t.name LIKE N'%' + @name + N'%' ESCAPE N'\'
  AND s.name = @schema
  AND t.create_date >= @from;
```

Owner compares against `USER_NAME(OBJECTPROPERTY(object_id, 'OwnerId'))` for objects,
`USER_NAME(COALESCE(principal_id, schema owner))` for user-defined types, `USER_NAME(principal_id)`
for schemas, `USER_NAME(owning_principal_id)` for database users and roles †, and
`SUSER_SNAME(owner_sid)` for databases. Creation Date predicates are half-open ranges on
`create_date` with typed `datetime2` parameters (`>= @from AND < @before`, wrapped in `NOT (…)` for
`Not between`).

## 10. Linux adaptation
None.

## 11. Acceptance criteria
- [ ] Tables ▸ Filter ▸ Filter Settings opens the dialog showing the server and database names.
- [ ] Name Contains `Cust` then OK shows only tables whose name contains "cust" in any case, and the folder reads `Tables (filtered)`.
- [ ] Adding Schema Contains `Sales` further restricts the list (AND).
- [ ] Remove Filter is disabled on an unfiltered folder and restores the full list on a filtered one.
- [ ] Reopening the dialog on a filtered folder shows the current criteria.
- [ ] Clear Filter empties all value cells.
- [ ] A value of `50%` matches only names containing the literal text `50%`.
- [ ] Creation Date Between two dates lists only objects created in that range.
- [ ] The Filter toolbar button is disabled when a table node (not a folder) is selected.
- [ ] Filters do not survive disconnect/reconnect.

## 12. Dependencies
OE-001, OE-002, OE-004.

## 13. Sources
- Reference capture (version 22.12, 2026-11-19): `docs/reference-captures/dialogs.md` D-FILTER-TABLES.
- https://learn.microsoft.com/ssms/object/manage-objects-by-using-object-explorer (filtering section)
- https://learn.microsoft.com/ssms/tutorials/ssms-tricks (Filter ▸ Filter Settings / Remove Filter; screenshots `filter-settings.png`, `filter-by-name.png`, `filter-by-schema.png`, `remove-filter.png`)
- https://learn.microsoft.com/ssms/object/object-explorer-details-pane (Filter button in details)
