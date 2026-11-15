# OE-003 Object Explorer node icons

## 1. ID & name
`OE-003` Object Explorer node icons

## 2. Purpose
Assigns an icon concept to every node type and state so that TSDM's original icon set can be
drawn and wired consistently. No artwork is copied from the reference app.

## 3. Phase / Priority
Phase 1. Priority: must (a placeholder set is acceptable for the first builds; final artwork is
should).

## 4. Layout
- Size 16×16 logical px, SVG source, rendered at 1×, 1.5×, 2×.
- One icon left of the node text; state is shown by a small overlay badge in the bottom-right
  quadrant (8×8).
- Light and dark theme variants. Shapes must be distinguishable without color.

What the reference screenshots show (for orientation only): server = small tower/box with a
green circular badge when running; folders = tan folder; database = cylinder (yellow in older
versions, dark gray in newer ones); table = grid. Everything else is `UNSPECIFIED (OQ-012)`;
the concepts below are TSDM's own.

## 5. Controls

| Icon key | Used by | Concept to draw |
| --- | --- | --- |
| `server` | server root | rack unit / tower with a small plug |
| `server.disconnected` | root after connection loss | same + gray "x" badge |
| `folder` | every folder node | closed folder |
| `folder.filtered` | folder with active filter | folder + funnel badge |
| `database` | database | cylinder |
| `database.system` | master, model, msdb, tempdb | cylinder + gear badge † |
| `database.snapshot` | database snapshot | cylinder + camera badge |
| `database.offline` | OFFLINE | cylinder + red down-arrow badge |
| `database.restoring` | RESTORING, RECOVERING | cylinder + green circular-arrow badge |
| `database.warning` | SUSPECT, RECOVERY_PENDING, EMERGENCY | cylinder + yellow triangle badge |
| `database.readonly` | read-only | cylinder + padlock badge |
| `database.singleuser` | SINGLE_USER / RESTRICTED_USER | cylinder + single person badge |
| `table` | user table | 3×3 grid with header row |
| `table.system` | system table | grid + gear badge |
| `table.temporal` | system-versioned table | grid + clock badge |
| `table.external` | external table | grid + outward arrow badge |
| `table.graph` | node/edge table | grid + two linked dots badge |
| `column` | column | single vertical column strip |
| `column.pk` | primary key column | gold key |
| `column.fk` | foreign key column | gray key |
| `column.computed` | computed column | column strip + `ƒ` badge † |
| `key.primary` | PK constraint | gold key |
| `key.unique` | unique constraint | key + `U` badge |
| `key.foreign` | FK constraint | gray key with link |
| `constraint.check` | check constraint | check mark in box |
| `constraint.default` | default constraint | box with `=` |
| `trigger` | DML/DDL trigger | lightning bolt |
| `trigger.disabled` | disabled trigger | bolt + red down-arrow badge |
| `index` | non-clustered index | stacked lines with pointer |
| `index.clustered` | clustered index | stacked lines, bold top |
| `index.columnstore` | columnstore index | vertical bars |
| `index.disabled` | disabled index | index + red down-arrow badge |
| `statistics` | statistics | small bar chart |
| `view` | view | grid behind glasses / overlapping grid |
| `synonym` | synonym | curved arrow to a dot |
| `procedure` | stored procedure | document with gear |
| `function.scalar` | scalar function | `ƒx` |
| `function.table` | table-valued function | `ƒ` over a grid |
| `function.aggregate` | aggregate | `Σ` |
| `parameter` | input parameter | `@` with right arrow |
| `parameter.output` | output parameter / return value | `@` with left arrow |
| `type` | user-defined type | `T` in a box |
| `type.table` | table type | `T` over a grid |
| `sequence` | sequence | `1 2 3` |
| `schema` | schema | bracket pair `[ ]` with dot |
| `user` | database user | person |
| `user.disabled` | user without CONNECT | person + red down-arrow badge |
| `role` | database/server role | two people |
| `role.application` | application role | two people + window badge |
| `login` | login | person with key |
| `login.disabled` | disabled login | login + red down-arrow badge |
| `credential` | credential | badge card |
| `linkedserver` | linked server | two servers linked |
| `backupdevice` | backup device | disk with arrow |
| `filegroup` | filegroup | stacked files |
| `partition` | partition scheme/function | split rectangle |
| `xesession.running` | started XEvent session | session glyph + green play badge |
| `xesession.stopped` | stopped session | session glyph + red stop badge |
| `errorlog` | error log entry | document with exclamation |
| `agent` | Agent root | clock/calendar with gear |
| `agent.stopped` | Agent not running | same + red stop badge |
| `loading` | `(expanding...)` placeholder | animated spinner |

The source confirms one state convention: a running Extended Events session has a green icon,
a stopped one a red icon.

## 6. Menus & context menus
None.

## 7. Behavior
1. Icon key is a pure function of node type + state flags from the folder query (OE-002 §9).
2. Badge priority when several states apply: disconnected > offline > warning > restoring >
   read-only > single-user > system.
3. Icons update when the parent folder is refreshed, not live.
4. Unknown node types fall back to a generic "object" glyph (hollow square) and log a warning to
   the Output window.
5. The same icon keys are reused by OED (OE-008), the Generate Scripts object tree (DLG-009) and
   IntelliSense completion lists (QE-004).

## 8. Keyboard shortcuts
None.

## 9. SQL it runs
None of its own; state columns come from OE-002 queries (`state_desc`, `is_read_only`,
`user_access_desc`, `is_disabled`, `is_primary_key`, `type_desc`).

## 10. Linux adaptation
Icons are bundled with the application, not taken from the desktop icon theme, so that node
meaning is identical on every desktop. Only generic actions (copy, save) may use theme icons.

## 11. Acceptance criteria
- [ ] Every node type listed in OE-002 resolves to an icon key in this table.
- [ ] No icon file is derived from the reference app's artwork.
- [ ] An offline database shows the offline badge and a read-only one the padlock badge.
- [ ] A primary key column shows the key icon; a plain column shows the column icon.
- [ ] A disabled login shows the down-arrow badge.
- [ ] Icons render sharply at 100 %, 150 % and 200 % scaling in light and dark themes.
- [ ] A filtered folder shows the funnel badge.

## 12. Dependencies
OE-002.

## 13. Sources
- https://learn.microsoft.com/ssms/sql-server-management-studio-ssms (screenshot `ssms.png`)
- https://learn.microsoft.com/ssms/tutorials/scripting-ssms (green/red session icons; screenshot `scripttable.png`)
- https://learn.microsoft.com/ssms/configure-wmi-to-show-server-status-in-sql-server-tools (server status badge depends on WMI)
