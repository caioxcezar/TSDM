# Open questions

What the sources still do not define after the second pass (16 Nov 2026). Each entry states the
best guess the specs use, so implementation is never blocked. In spec files these appear as
`UNSPECIFIED (OQ-nnn)`; individual best-guess items inside tables and lists are marked `†` and
belong to the question listed for that spec (OQ-048 for specs with no specific question).

**How to resolve.** Nearly all remaining questions need direct observation of a running version
22 (screenshots of the menu or dialog in question, or a short screen recording). When one is
resolved: update the spec, remove its markers, and move the entry to "Resolved" with the date.

IDs are stable; never reuse one.

## Top questions

| ID | Question | Why it matters |
| --- | --- | --- |
| OQ-002 | The File, Edit, View (version 22), Query and Window menus are not in any screenshot or page. | Every command's position; SH-002 rows marked †. |
| OQ-011 | Context menus of the server node, table, view, procedure, function, login and other nodes in version 22 (only the database, Tasks and Indexes menus are in v22 screenshots; table and Tables-folder menus come from v21). | OE-004, the most-used menus in the product. |
| OQ-017 | The Query Results option pages (Results to Grid, Results to Text in detail) and the Query Execution Advanced/ANSI pages are not documented in either version; only a few of their settings are named on the live query-results page. | QE-006, QE-008, DLG-010 defaults. |
| OQ-018 | Results grid details: selection model, NULL cell styling, initial column widths, value formats per type, context menu. | RS-001, RS-002; users notice every difference here. |
| OQ-020 | Options settings that appear in neither the documentation nor the screenshots (Tabs and Windows, Text Editor pages, Editor Tab and Status Bar, Fonts and Colors display items). | DLG-010 items marked †. |

## Shell

| ID | Spec | Question | Best guess in the spec |
| --- | --- | --- | --- |
| OQ-002 | SH-002 | Menus not covered by screenshots (see top). The top of the version 22 Tools menu is also cut off. | Tables in SH-002. |
| OQ-003 | SH-003 | Tooltip and action of the folder-with-magnifier button on the version 22 Standard toolbar. | Open Containing Folder. |
| OQ-004 | SH-001 | Default window size, minimum size, default dock widths. | 1280×800, min 800×500, Object Explorer 300 px. |
| OQ-005 | SH-005, QE-003, QE-007 | Status texts other than `Query executed successfully.` and the incremental-search texts. | Strings in QE-007 and SH-005. |
| OQ-006 | SH-006, QE-001 | Tab title elision rule; the tab context menu after the sixth item (screenshot is cut off). | Middle elision; menu rows 7–13 in SH-006. |
| OQ-043 | SH-008 | Property names and categories shown for a query connection in the Properties window. | Aggregate Status / Connection / Connection Details list in SH-008. |

## Object Explorer

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-010 | OE-002 | Node text formats (columns, indexes, parameters, database state suffixes) and the hierarchy below the levels seen in screenshots. | Tree and text rules in OE-002. |
| OQ-011 | OE-004 | See top questions. | Menus in OE-004. |
| OQ-012 | OE-003 | Icon semantics and state badges beyond those visible in screenshots. | Original icon concept table in OE-003. |
| OQ-013 | OE-005 | Operator list per property in Filter Settings; whether filters persist. | Operators in OE-005; session-only. |
| OQ-015 | OE-007 | Exact layout and context menu of the Edit Top rows grid (behavior is documented). | OE-007 §5–6. |
| OQ-016 | OE-008 | Default and optional columns per folder type in Object Explorer Details; search result columns. | Column table in OE-008. |

## Query editor and results

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-017 | QE-006, QE-007, QE-008 | See top questions. | Settings and defaults in QE-008 and DLG-010. |
| OQ-018 | RS-001 | See top questions. | RS-001 §5–7. |
| OQ-019 | RS-002 | CSV quoting default and separator; the layout of JSON, XML and Markdown exports. | Quoting on; layouts in RS-002. |
| OQ-022 | QE-004 | Completion triggers (after how many characters), filtering (prefix vs. contains), option values (maximum script size list, casing list). | QE-004 §5–7. |
| OQ-035 | RS-004 | Message formats other than `Commands completed successfully.` and `Completion time:` (rows affected, error header, loop messages). | Formats in RS-004. |
| OQ-036 | QE-001 | Wording and buttons of the save and uncommitted-transaction prompts. | Yes/No/Cancel with texts in QE-001. |
| OQ-044 | QE-006 | Client Statistics row labels and trial handling. | Three sections in QE-006. |

## Dialogs

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-020 | DLG-010 | See top questions. | DLG-010 items marked †. |
| OQ-021 | DLG-008 | Table Designer menu and toolbar beyond the documented items; sub-dialog layouts (their pages were removed before the snapshot); when re-creation is used; post-save notifications. | DLG-008 §5–7. |
| OQ-045 | DLG-002 | Left-column Connection and Progress panels; Script menu entries beyond the two documented; default dialog size. | DLG-002 §4–6. |

## Phase 2

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-029 | P2-001 | Plan viewer details: tooltip fields, node text, context menu beyond zoom and compare, operator icon set. | P2-001 §4–6. |
| OQ-030 | P2-002 | Activity Monitor columns per pane and graph window. | Tables in P2-002; refresh 10 s. |
| OQ-032 | P2-015 | Full list of Query Store views (four are documented) and their controls. | Seven views in P2-015. |
| OQ-033 | P2-016 | List and content of standard reports (not enumerated in the source). | Report set in P2-016. |
| OQ-040 | P2-003 | Template folder list and template wording. | Original templates for the common object types. |
| OQ-047 | P2-014 | XEvent viewer toolbar, default columns, the two profiler session definitions, live-data transport on Linux. | P2-014. |

## General

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-048 | DLG-001, DLG-003, DLG-004, DLG-005, DLG-007, DLG-011, QE-002, QE-005, OE-001, OE-006, RS-003, P2-004 to P2-013, P2-017, P2-018 | Small details marked † in specs that have no specific question: exact message wording, minor labels, dialog layouts where only field names are documented. | Inline in each spec. |

## Resolved

| ID | Resolution | Date |
| --- | --- | --- |
| OQ-001 | Match version 22 where documented, else version 21 (project decision). | 2026-11-16 |
| OQ-007 | Phase 1 uses the classic Connect dialog; the modern dialog is P2-017 (project decision). | 2026-11-16 |
| OQ-008 | Integrated authentication = Kerberos with the user's `kinit` ticket (project decision; DLG-001 §10). | 2026-11-16 |
| OQ-009 | Phase 1 Entra support = interactive (MFA) only; other Entra methods are Phase 2 (project decision). | 2026-11-16 |
| OQ-014 | Scripts must be equivalent, not byte-identical; equivalence rule in OE-006 §9 (project decision). | 2026-11-16 |
| OQ-023 | Server Properties pages taken from the version 22 live pages (DLG-003). | 2026-11-16 |
| OQ-024 | Shortcut conflicts resolved by the live version 22 shortcut page plus scope rules (SH-007 §7 rule 5). | 2026-11-16 |
| OQ-025 | Themes: Tools ▸ Theme ▸ menu from version 22 screenshots; TSDM ships Light, Dark, Use system setting (SH-001). | 2026-11-16 |
| OQ-026 | Linux cancel shortcut: Alt+Pause plus Alt+End (TSDM decision, SH-007 §10). | 2026-11-16 |
| OQ-027 | Catalog queries are TSDM's design, targeted at engine 14.x and covered by integration tests (OE-002 §9). | 2026-11-16 |
| OQ-028 | New files: UTF-8 with signature and LF, both configurable (TSDM decision, QE-001 §10). | 2026-11-16 |
| OQ-031 | Agent dialogs specified field by field from the Agent F1 pages (P2-013); remaining layout details fall under OQ-048. | 2026-11-16 |
| OQ-034 | Minimum engine SQL Server 2017 (14.x) (project decision; OE-002 §7). | 2026-11-16 |
| OQ-037 | New-database file defaults come from `model` (documented; DLG-005). | 2026-11-16 |
| OQ-038 | Group by schema: toolbar toggle and default setting documented in the 22.4 release notes, toolbar position confirmed by screenshot (OE-001, OE-002). | 2026-11-16 |
| OQ-039 | "Save as notebook" omitted (notebooks are a separate tool); UTF-8 default for script files (DLG-009). | 2026-11-16 |
| OQ-041 | No start page; the version 22 "Start window" startup choice is out of scope (SH-001). | 2026-11-16 |
| OQ-042 | Command-line arguments documented by the command-line utility page and the 22.0 release notes (SH-001). | 2026-11-16 |
| OQ-046 | Import/export wizard specified from the real wizard documentation (P2-010). | 2026-11-16 |
| — | Filter Settings dialog layout confirmed from the tutorial screenshot; operator lists remain under OQ-013. | 2026-11-15 |
| — | Edit-rows grid behavior confirmed from the results-pane pages (NULL entry, ESC, paste, delete, concurrency); layout remains under OQ-015. | 2026-11-16 |
