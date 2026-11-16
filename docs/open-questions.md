# Open questions

Everything the source documentation does not define. Each entry has the best guess the specs
currently use, so implementation is never blocked; answering a question may change the named
spec. In spec files these appear as `UNSPECIFIED (OQ-nnn)`; individual best-guess items inside
tables are marked `†` and belong to the question listed for that spec.

**How to resolve.** Most of these can only be settled by observing the reference app (version
22) directly, because its documentation is silent. When one is resolved: update the spec, remove
the marker there, and move the entry to the "Resolved" section at the bottom with the date.

IDs are stable; never reuse one. OQ-019, 021, 023, 029 and 040 cover whole specs whose
undocumented items are marked only with `†` in the spec text, so those IDs do not appear inline.

## Top questions (decide first)

These change scope or architecture, not just a label.

| ID | Question | Why it matters |
| --- | --- | --- |
| OQ-001 | The public documentation snapshot describes versions 20/21; version 22 is known only from release notes. Is "match version 22" a hard requirement where 22 differs? | Affects the connection dialog (OQ-007), Options (OQ-020), themes (OQ-025). |
| OQ-007 | Build the classic Connect dialog (fully documented) or the newer default dialog of version 22 (only a field list is documented)? | Largest single UI decision in the Connection epic. |
| OQ-002 | Menus are mostly undocumented. Accept the best-guess menu tree in SH-002, or capture the real menus from a running reference app first? | Every command name and position in the app. |
| OQ-034 | Minimum engine version to support (guess: 11.0 / 2012). | Catalog queries, `DROP … IF EXISTS`, `sys.dm_os_host_info`, feature folders. |
| OQ-008 | Is Kerberos (ticket cache) an acceptable replacement for Windows Authentication, and is it required for the first release? | Driver choice and test infrastructure (needs a KDC). |
| OQ-009 | Which Entra methods are required on Linux, if any, for the first release? | Adds an identity library and browser flow. |
| OQ-027 | All catalog queries are TSDM's own design. Is a reviewed query catalog (permissions, performance on 100k-object databases) required before implementation? | Object Explorer speed and correctness. |
| OQ-014 | Must generated scripts match the reference's output byte for byte, or only be semantically equivalent? | Scripter effort differs by an order of magnitude. |

## Shell

| ID | Spec | Question | Best guess in the spec |
| --- | --- | --- | --- |
| OQ-002 | SH-002 | Exact items, order and separators of File, Edit, Window, Help and Project menus. | Tables in SH-002; View, Tools and Query follow documented screenshots/lists. |
| OQ-003 | SH-003 | Exact Standard toolbar buttons, tooltips and Find box behavior. | 17 controls in SH-003 derived from screenshots. |
| OQ-004 | SH-001 | Default window size, minimum size, default dock widths. | 1280×800, min 800×500, Object Explorer 300 px. |
| OQ-005 | SH-005, QE-003, QE-007 | Exact status texts other than `Query executed successfully.`; panel order in the application status bar. | Strings listed in QE-007 and SH-005. |
| OQ-006 | SH-006, QE-001 | Tab title truncation rule, new-tab position, full tab context menu. | Middle elision at 40 chars; new tabs to the left; menu in SH-006. |
| OQ-024 | SH-007 | The shortcut page lists conflicting bindings (old vs. new plan/results shortcuts; Ctrl+U; Ctrl+L; Ctrl+M as both command and chord prefix). Which win? | Ctrl+L/M/D/T/Shift+F for query commands; Ctrl+U = database list; Ctrl+M chord resolved by a 250 ms wait. |
| OQ-025 | SH-001 | Themes to ship and default theme. | Light and Dark, following the desktop. |
| OQ-026 | SH-007 | Default cancel shortcut on keyboards without Pause/Break. | Alt+Pause plus Ctrl+Shift+Esc. |
| OQ-041 | SH-001 | Is there any start page or empty-state content? | None; plain document well. |
| OQ-042 | SH-001 | Command-line arguments. | `-S -d -U -A -nosplash`, file names. |
| OQ-043 | SH-008 | Property names and categories shown for a query connection. | Aggregate Status / Connection / Connection Details list in SH-008. |

## Connection

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-007 | DLG-001 | Classic vs. newer dialog (see top questions); MRU size; "Browse for more". | Classic layout; 20 MRU entries; no browse. |
| OQ-008 | DLG-001 | Kerberos UX: label, no-ticket message, SPN failures. | Label `Kerberos Authentication`; `kinit` guidance text. |
| OQ-009 | DLG-001 | Entra flows on Linux (browser vs. device code; default credential chain). | Browser with loopback redirect, device-code fallback; Integrated not offered. |

## Object Explorer

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-010 | OE-002 | Complete node hierarchy below the documented top levels; node text formats (columns, indexes, parameters, database state suffixes). | Tree and text rules in OE-002. |
| OQ-011 | OE-004 | Context menu content per node type (only table and Tables-folder menus are documented). | Menus in OE-004. |
| OQ-012 | OE-003 | Icon semantics and state badges. | Original icon concept table in OE-003. |
| OQ-013 | OE-005 | Operator lists per property; wildcard handling; whether filters persist. | Operators in OE-005; literal matching; session-only. |
| OQ-014 | OE-006 | Exact script text (headers, SET options, WITH clauses, ordering). | Shapes in OE-006 §9. |
| OQ-015 | OE-007 | Edit grid: layout, context menu, commit and conflict rules, read-only types. | OE-007 §5–7. |
| OQ-016 | OE-008 | Default and optional columns per folder type; search result columns. | Column table in OE-008. |
| OQ-027 | OE-002 | Catalog queries (see top questions). | Query table in OE-002 §9. |
| OQ-034 | OE-002 | Minimum engine version. | 11.0. |
| OQ-038 | OE-002 | Group-by-schema behavior and default (version 22.4 feature). | Off by default; per-schema subfolders. |

## Query editor and results

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-017 | QE-006, QE-007, QE-008 | The Query Results option pages (General, Results to Grid, Results to Text), the Execution ▸ Advanced and ANSI pages, and the "Editor Tab and Status Bar" page are not in the snapshot. | Settings and defaults in QE-008 and DLG-010. |
| OQ-018 | RS-001 | Grid selection model, NULL styling, initial column widths, type rendering, context menu. | RS-001 §5–7. |
| OQ-019 | RS-002 | CSV quoting default, separator, exact save formats and their layouts. | Quoting on by default; formats table in RS-002. |
| OQ-022 | QE-004 | IntelliSense triggers, filtering (prefix vs. contains), option values (max script size, casing), metadata queries. | QE-004 §5–9. |
| OQ-028 | QE-001 | Default encoding and line endings for new files on Linux. | UTF-8 with signature; LF. |
| OQ-035 | RS-004 | Exact message formats (rows affected, error header, completion time, loop messages). | Formats in RS-004. |
| OQ-036 | QE-001 | Wording and buttons of the save and uncommitted-transaction prompts. | Yes/No/Cancel with texts in QE-001. |
| OQ-044 | QE-006 | Client Statistics row labels and trial handling. | Three sections in QE-006. |

## Dialogs

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-020 | DLG-010 | Full Options tree; version 22 "unified settings" replaces parts of the dialog. Follow the classic dialog or the new tabbed settings? | Classic dialog with the tree in DLG-010. |
| OQ-021 | DLG-008 | Table Designer: menu, toolbar, sub-dialog property lists, when re-creation is used, post-save notifications. | DLG-008 §5–7. |
| OQ-023 | DLG-003 | Server Properties page layouts and which options appear on Advanced. | Wireframes in DLG-003. |
| OQ-037 | DLG-005 | Default file sizes/growth shown for a new database; Change Autogrowth layout. | Values read from `model`; sub-dialog in DLG-005. |
| OQ-039 | DLG-009 | Keep or drop "Save as notebook"; default text encoding of script files. | Dropped; UTF-8 default with Unicode/ANSI kept. |
| OQ-045 | DLG-002 | Left-column Connection and Progress panels; Script menu entries beyond the two documented; default dialog size. | DLG-002 §4–6. |

## Phase 2

| ID | Spec | Question | Best guess |
| --- | --- | --- | --- |
| OQ-030 | P2-002 | Activity Monitor columns per pane, graph window, refresh intervals. | Tables in P2-002; default 10 s. |
| OQ-029 | P2-001 | Plan viewer details: tooltip fields, node text, context menu beyond zoom, operator icon set. | P2-001 §4–6. |
| OQ-031 | P2-013 | Agent dialogs field by field (156 source pages not yet read in detail). | Summary in P2-013; needs a dedicated pass before implementation. |
| OQ-032 | P2-015 | Complete list of Query Store views and their controls. | Seven views in P2-015. |
| OQ-033 | P2-016 | List and content of standard reports (not enumerated in the source). | Report set in P2-016. |
| OQ-040 | P2-003 | Template folder list and the wording of shipped templates. | Original templates covering the common object types. |
| OQ-046 | P2-010 | The general export wizard was not part of the source set; is a flat-file export wizard wanted at all, given Save Results As exists? | Small TSDM-designed wizard, `could`. |
| OQ-047 | P2-014 | Viewer toolbar, default columns, session definitions, and how live data is read on Linux. | P2-014; ring-buffer polling fallback. |

## Resolved

| ID | Resolution | Date |
| --- | --- | --- |
| — | Filter Settings dialog layout confirmed from the tutorial screenshot (rows, buttons, description pane); only operator lists remain open under OQ-013. | 2026-11-15 |
| — | Edit-rows grid: typing `NULL` in capitals enters a null and nulls display in italics, confirmed from the source page; remaining items stay under OQ-015. | 2026-11-15 |
