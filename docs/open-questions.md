# Open questions

What the sources still do not define after the capture pass of 16–17 Nov 2026 (version 22.12
observed directly; transcriptions in `reference-captures/`). Each entry states the best guess the
specs use, so implementation is never blocked, and why the running app did not settle it. In
spec files these appear as `UNSPECIFIED (OQ-nnn)`; individual best-guess items inside tables and
lists are marked `†` and belong to the question listed for that spec (OQ-048 for specs with no
specific question).

**How to resolve.** Most remaining questions need a capture that the first pass could not or was
not allowed to take (see the "Why still open" column). When one is resolved: update the spec,
remove its markers, and move the entry to "Resolved" with the date.

IDs are stable; never reuse one.

## Top questions

| ID | Question | Why it matters |
| --- | --- | --- |
| OQ-021 | Table Designer behavior on Save: when re-creation is used and the post-save notifications. | DLG-008 §7. |
| OQ-005 | Wording for connecting, disconnection, file save and keyboard chords. | SH-005, QE-003, QE-007. |

## Shell

| ID | Spec | Question | Best guess in the spec | Why still open |
| --- | --- | --- | --- | --- |
| OQ-004 | SH-001 | Default window size, minimum size, default dock widths. | 1280×800, min 800×500, Object Explorer 300 px. | The reference restores the last size of an existing profile; a first-run size can only be seen on a fresh profile. Observed Object Explorer width ≈ 340 px at 1920 px. |
| OQ-005 | SH-005, QE-003, QE-007 | Wording for connecting, disconnection, file save and keyboard chords. G-Q6-CANCELLING confirms `Canceling query...`. | Strings in QE-007 and SH-005. | The capture pass did not exercise connecting, disconnection, file save or keyboard chords. |

## Object Explorer

| ID | Spec | Question | Best guess | Why still open |
| --- | --- | --- | --- | --- |
| OQ-010 | OE-002 | Database state suffixes (`(Offline)`, `(Restoring...)`, …) and the `Returns <type>` node of functions. | Text rules in OE-002. | Showing them needs databases in non-online states, which the capture rules did not allow creating; function parameters were not expanded. |
| OQ-012 | OE-003 | Icon semantics and state badges beyond those visible in screenshots. | Original icon concept table in OE-003. | Icons are described, not copied; a full badge inventory needs disabled/offline/system objects of every type. |
| OQ-015 | OE-007 | Exact layout and context menu of the Edit Top rows grid. | OE-007 §5–6. | Edit Top 200 Rows opens an editable grid; it was not opened under the look-don't-change rule. |

## Query editor and results

| ID | Spec | Question | Best guess | Why still open |
| --- | --- | --- | --- | --- |
| OQ-019 | RS-002 | CSV quoting and separator; the layout of JSON, XML, Excel and Markdown exports. | Quoting on; layouts in RS-002. | The Save Grid Results dialog was captured (types, encodings, defaults) but cancelled, so no file content was produced. |
| OQ-022 | QE-004 | Completion triggers (after how many characters) and filtering (prefix vs. contains). | QE-004 §5–7. | The option lists are now captured; typing behavior of the completion list was not exercised. |
| OQ-035 | RS-004 | Message formats for `GO n` loops, errors inside procedures, and provider headers when "Suppress provider message headers" is off. | Formats in RS-004. | The captured batches did not use `GO n`, procedure calls or that option. |
| OQ-036 | QE-001 | Wording and buttons of the uncommitted-transaction prompt on close. | Yes/No/Cancel text in QE-001. | Producing it needs an open transaction, outside the read-only rule. The save prompt is resolved. |
| OQ-044 | QE-006 | Client Statistics row labels and trial handling. | Three sections in QE-006. | Include Client Statistics was not turned on. |

## Dialogs

| ID | Spec | Question | Best guess | Why still open |
| --- | --- | --- | --- | --- |
| OQ-021 | DLG-008 | When re-creation is used; post-save notifications; the Choose Name dialog for a new table. | DLG-008 §7 (Choose Name: title `Choose Name`, prompt `Enter a name for the table:`, pre-filled `Table_<n>`, OK/Cancel. Existing-table failures show the SQL steps and server diagnostic in Post-Save Notifications. Re-creation runs for mid-table insert, reorder, identity and computed changes, and refuses tables whose features it cannot reproduce). | Menu, toolbar, sub-dialogs, change script and close prompt are captured; anything after Save needs saving, which the rules forbid. |

## Phase 2

| ID | Spec | Question | Best guess | Why still open |
| --- | --- | --- | --- | --- |
| OQ-029 | P2-001 | Plan viewer details: tooltip fields, node text, context menu beyond zoom and compare, operator icon set. | P2-001 §4–6. P-04 ships TSDM's original 32×32 SVG operator icon set (31 operator families + `generic` fallback). P-06 adds Compare Showplan's matching rule, region colours and badges, and the Showplan Analysis rows (P2-001 §7.8). | No execution plan was displayed. |
| OQ-030 | P2-002 | Activity Monitor columns per pane and graph window. | Tables in P2-002; refresh 10 s. | Activity Monitor was not opened. |
| OQ-032 | P2-015 | Full list of Query Store views and their controls. | Seven views in P2-015. P-41 implements the folder and Top Resource Consuming Queries with best-guess Configure presets and grid columns. P-42 adds Regressed Queries (Recent / History Configure, regression math in P2-015 §9) and Force / Unforce Plan. P-43 adds the other five views (per report differences in P2-015 §5) and the Database Properties Query Store page (DLG-004 §4). | The Query Store folder was not expanded (only the database Query Store properties page was captured). |
| OQ-033 | P2-016 | Content of each standard report. | Report set and layout in P2-016. | The report **lists** are now captured; no report was run. P-44 ships best-guess content for Activity - Top Connections and Index Usage Statistics. |
| OQ-047 | P2-014 | XEvent viewer toolbar, default columns, the two profiler session definitions, live-data transport on Linux. | P2-014. P-38 implements the session definitions, the ring-buffer polling transport and a Start / Pause / Stop / Clear toolbar; P-40 adds Filters, Choose Columns (including merged columns), Grouping/Aggregation, Find, and CSV Export. | The session menus and options are captured; Launch Session was not run. |

## General

| ID | Spec | Question | Best guess | Why still open |
| --- | --- | --- | --- | --- |
| OQ-049 | SH-002, SH-005 | Whether TSDM should also offer a manual Help ▸ Check for Updates item next to the startup check of AppImage and Windows portable builds (S-38). | No menu item; the startup check and its setting only. | A product decision, not a capture: the reference's item checks its own installer channel. |
| OQ-048 | SH-001, DLG-001, DLG-003, DLG-004, DLG-005, DLG-007, DLG-010, DLG-011, QE-002, QE-004, QE-005, OE-001, OE-004, OE-006, RS-001, RS-003, P2-004 to P2-013, P2-017, P2-018 | Small details marked † in specs that have no specific question: messages not triggered, list values of drop-downs that were not opened, dark-theme colors, behavior for logins with limited permissions. | Inline in each spec. | Each needs a targeted capture (dark theme, a low-privilege login, opening the specific drop-down). |

The QE-005 Ctrl+U shortcut and inline database completion behavior were established in
[issue #550](https://github.com/caioxcezar/TSDM/issues/550).

## Resolved

| ID | Resolution | Date |
| --- | --- | --- |
| OQ-003 | The folder-with-magnifier button on the Standard toolbar is `Start Window`; TSDM omits it. Button 3 is `Open File (Ctrl+O)` with the File ▸ Open drop-down (SH-003, M-TB-STANDARD). | 2026-11-19 |
| OQ-013 | Filter Settings operators and value lists captured; filters are lost on disconnect (OE-005, D-FILTER-TABLES). | 2026-11-19 |
| OQ-016 | Object Explorer Details columns per folder, toolbar tooltips and search behavior (exact match without wildcards; Name, Type, Schema, Path) captured (OE-008, C-OED-HEADER, W-OED). | 2026-11-19 |
| OQ-020 | Legacy Keyboard and Editor Tab and Status Bar pages and the per-setting gear menu captured (DLG-010, QE-007, D-OPTIONS-LEGACY, C-OPTIONS-GEAR). | 2026-11-19 |
| OQ-040 | Template Browser root `SQL Server Templates` and its 47 folders captured; TSDM ships original templates in 44 of them (P2-003, W-TEMPLATES). | 2026-11-19 |
| OQ-043 | Properties window rows and descriptions for a query connection captured (SH-008, W-PROPERTIES). | 2026-11-19 |
| OQ-002 | Every top-level menu and submenu captured in both contexts (no document; query editor active) and applied to SH-002 (M-* captures). Only Recent Files was empty on the capture profile. | 2026-11-17 |
| OQ-006 | Tab elision (middle `...` to fit the 215 px maximum tab width), new-tab position (left by default) and the full document-tab context menu captured (C-TAB, Environment ▸ Tabs); SH-006, QE-001. | 2026-11-17 |
| OQ-011 | Context menus of every Object Explorer node type present on the test server captured (C-* captures) and applied to OE-004, including default (bold) actions and the Script … as matrix in OE-006. | 2026-11-17 |
| OQ-017 | Query Options (all pages) and Tools ▸ Options Query Execution / Query Results pages captured (D-QUERYOPTIONS, options.md) and applied to QE-008, DLG-010, RS-002, RS-003. | 2026-11-17 |
| OQ-018 | Results grid captured: NULL styling, column widths, value formats per type (including locale-dependent money/float), selection model, context menu, clipboard text, multiple and empty result sets (G-* captures); RS-001, RS-002. | 2026-11-17 |
| OQ-045 | Properties dialog frame captured: Select a page / Connection / Progress panels, Script menu, sizes, wizard frame (D-FRAME, D-GENSCRIPTS); DLG-002. | 2026-11-17 |
| OQ-001 | Match version 22 where documented, else version 21 (project decision). | 2026-11-16 |
| OQ-007 | Phase 1 uses the classic Connect dialog; the modern dialog is P2-017 (project decision). Once P2-017 shipped, Modern became the default Connection Experience and Classic stays selectable (project decision, 2026-12-17). | 2026-11-16 |
| OQ-008 | Integrated authentication = Kerberos with the user's `kinit` ticket (project decision; DLG-001 §10). | 2026-11-16 |
| OQ-009 | Phase 1 Entra support = interactive (MFA) only; other Entra methods are Phase 2 (project decision). | 2026-11-16 |
| OQ-014 | Scripts must be equivalent, not byte-identical; equivalence rule in OE-006 §9 (project decision). | 2026-11-16 |
| OQ-023 | Server Properties pages taken from the version 22 live pages (DLG-003). | 2026-11-16 |
| OQ-025 | Themes: Tools ▸ Theme lists 13 named themes plus Use system setting, mapped to TSDM palettes in SH-001 §7; the current named theme's swatch is framed and Use system setting shows a bullet (●) when current (observed 2026-11-19). | 2026-11-19 |
| OQ-024 | Shortcut conflicts resolved by the live version 22 shortcut page plus scope rules (SH-007 §7 rule 5). | 2026-11-16 |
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
