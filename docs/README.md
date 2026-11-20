# TSDM specification index

TSDM (Transactional SQL Database Management) is a Linux desktop application for administering and
querying SQL Server–compatible database engines. These documents specify its user interface and
behavior. They are modeled on the documented behavior of an existing Windows administration tool,
called **the reference app** throughout (current major version: 22).

## Getting Started

Launch TSDM and choose **File → Connect Object Explorer**. Enter the server address,
choose an authentication method, and connect. See [Connect to Server](dialogs/DLG-001-connect-to-server.md)
for connection settings and authentication requirements.

## Tips and Tricks

- Press **Ctrl+N** to open a SQL editor.
- Select a T-SQL keyword in the editor and press **F1** to search the online T-SQL reference.
- Open **Help → About TSDM → Copy Info** to copy component versions for a bug report.

## Implementation issues

Use the [issue map](issue-map.md) to find the GitHub issue and milestone for each backlog key.

## How the specs are organized

| Folder | Contents |
| --- | --- |
| `shell/` | Main window, menus, toolbars, status bar, docking, shortcuts, Properties window |
| `dialogs/` | Connect dialog, properties dialogs, designers, wizards, Options |
| `object-explorer/` | The server tree, its menus, filtering, scripting, details window |
| `query-editor/` | Editor tabs, editing, execution, IntelliSense, result panes |
| `results/` | Results grid, copy/save, text results, messages |
| `phase2/` | Medium-detail specs for later features |

Top-level files:

- [glossary.md](glossary.md): terms used in the specs
- [out-of-scope.md](out-of-scope.md): what TSDM will not implement
- [open-questions.md](open-questions.md): every `UNSPECIFIED` item, collected
- [coverage.md](coverage.md): every source page read, mapped to a spec
- [backlog.md](backlog.md): proposed issue list

## Spec template

Every spec file uses the same 13 headings in the same order: ID & name, Purpose, Phase/Priority,
Layout, Controls, Menus & context menus, Behavior, Keyboard shortcuts, SQL it runs,
Linux adaptation, Acceptance criteria, Dependencies, Sources. A heading with nothing to say is
kept and marked "None" so that tooling can rely on the structure.

## Conventions

- **IDs** are stable: `SH` shell, `DLG` dialogs, `OE` Object Explorer, `QE` query editor,
  `RS` results, `P2` phase 2. Never renumber; retire an ID instead.
- **Evidence markers.** The source documentation is the truth. Where it is silent, the spec
  still gives a concrete value so work can proceed, tagged `UNSPECIFIED (OQ-nnn)` and listed in
  `open-questions.md`. In tables, a `†` after an item means the same thing: the item is a best
  guess based on general familiarity with the reference app, not on a source page. A table
  whose caption says "all rows †" is entirely best guess.
- **Naming.** UI text never uses the reference app's product name or its vendor's branding.
  The product is "TSDM". Engine-level terms that are protocol or SQL facts
  (`SQL Server Authentication`, `sys.databases`, T-SQL) are kept because users must recognize them.
- **Icons** are described by meaning only. TSDM ships original artwork.
- **Wireframes** are ASCII, sizes are approximate device-independent pixels.
- **Shortcuts** are written `Ctrl+K, Ctrl+C` for a two-step chord.

## Sources and decisions

**Source priority** (decision of 16 Nov 2026): match version 22 where it is documented, else
version 21. Evidence used, in that order:

0. Direct observation of the running version 22.12 (16–17 Nov 2026), transcribed in
   [`reference-captures/`](reference-captures/) (menus, context menus, options, results grid,
   Table Designer, dialogs, messages). Where a capture and an older page disagree, the capture
   wins; specs cite capture IDs such as `M-FILE-QE` or `G-Q1-MESSAGES` in their Sources.
1. The live site `https://learn.microsoft.com/ssms/` for version 22 pages (release notes,
   keyboard shortcuts, server-properties pages, query results, rename tabs, formatter, connection
   pooling, presenter mode, connection quickstart). Copies are in `research/live/` with their
   images in `research/live/media/`.
2. Version 22 screenshots supplied by the project owner in `research/screenshots/` (menus,
   toolbars, Object Explorer menus, the new connection dialog, the settings page). They are the
   source of truth for the menus and toolbars they show; menus they do not show stay marked as
   guesses.
3. The documentation repository `MicrosoftDocs/sql-docs`, folder `docs/ssms`, at commit
   `cddb8a6` (10 Feb 2025), the last commit that contains the tool's documentation (versions
   20/21), plus pages elsewhere in that repository (database, server, login, table properties;
   backup/restore; Activity Monitor; the Import and Export Wizard under
   `docs/integration-services/import-export-data`).

**Other decisions**

- [ADR-0001](decisions/ADR-0001-stack.md) accepts C# on .NET 10, Avalonia and SqlClient with conditions (19 Nov 2026).
- [ADR-0003](decisions/ADR-0003-sql-parser.md) records the T-SQL parser evaluation and choice.
- Phase 1 uses the classic Connect dialog (DLG-001); the modern dialog is P2-017.
- Minimum supported engine: SQL Server 2017 (14.x).
- Integrated authentication = Kerberos through the user's `kinit` ticket; Phase 1 Entra support
  is the interactive method only.
- Generated scripts must be equivalent to the reference's output, not byte-identical (OE-006).

`coverage.md` lists every page read and how closely; `open-questions.md` lists what is still
unknown.

## Spec list

### Shell
| ID | Spec |
| --- | --- |
| SH-001 | [Main window shell](shell/SH-001-main-window.md) |
| SH-002 | [Menu bar](shell/SH-002-menu-bar.md) |
| SH-003 | [Standard toolbar](shell/SH-003-standard-toolbar.md) |
| SH-004 | [SQL Editor toolbar](shell/SH-004-sql-editor-toolbar.md) |
| SH-005 | [Status bar](shell/SH-005-status-bar.md) |
| SH-006 | [Docking and tabbed windows](shell/SH-006-docking-windows.md) |
| SH-007 | [Keyboard shortcuts](shell/SH-007-keyboard-shortcuts.md) |
| SH-008 | [Properties window](shell/SH-008-properties-window.md) |

### Dialogs
| ID | Spec |
| --- | --- |
| DLG-001 | [Connect to Server](dialogs/DLG-001-connect-to-server.md) |
| DLG-002 | [Common dialog frame](dialogs/DLG-002-dialog-frame.md) |
| DLG-003 | [Server Properties](dialogs/DLG-003-server-properties.md) |
| DLG-004 | [Database Properties](dialogs/DLG-004-database-properties.md) |
| DLG-005 | [New Database](dialogs/DLG-005-new-database.md) |
| DLG-006 | [Table Properties](dialogs/DLG-006-table-properties.md) |
| DLG-007 | [Login (New and Properties)](dialogs/DLG-007-login.md) |
| DLG-008 | [Table Designer](dialogs/DLG-008-table-designer.md) |
| DLG-009 | [Generate Scripts wizard](dialogs/DLG-009-generate-scripts.md) |
| DLG-010 | [Options](dialogs/DLG-010-options.md) |
| DLG-011 | [Delete Object](dialogs/DLG-011-delete-object.md) |

### Object Explorer
| ID | Spec |
| --- | --- |
| OE-001 | [Window and toolbar](object-explorer/OE-001-window.md) |
| OE-002 | [Tree hierarchy](object-explorer/OE-002-tree-hierarchy.md) |
| OE-003 | [Node icons](object-explorer/OE-003-icons.md) |
| OE-004 | [Context menus](object-explorer/OE-004-context-menus.md) |
| OE-005 | [Filter](object-explorer/OE-005-filter.md) |
| OE-006 | [Script As](object-explorer/OE-006-script-as.md) |
| OE-007 | [Select Top / Edit Top rows](object-explorer/OE-007-select-edit-rows.md) |
| OE-008 | [Object Explorer Details](object-explorer/OE-008-details.md) |

### Query Editor
| ID | Spec |
| --- | --- |
| QE-001 | [Editor window and tabs](query-editor/QE-001-editor-tabs.md) |
| QE-002 | [Text editing and syntax coloring](query-editor/QE-002-editing-coloring.md) |
| QE-003 | [Execute, cancel, parse](query-editor/QE-003-execute.md) |
| QE-004 | [IntelliSense](query-editor/QE-004-intellisense.md) |
| QE-005 | [Connection and database selector](query-editor/QE-005-connection-database.md) |
| QE-006 | [Result panes and destinations](query-editor/QE-006-result-panes.md) |
| QE-007 | [Editor status bar](query-editor/QE-007-status-bar.md) |
| QE-008 | [Query Options](query-editor/QE-008-query-options.md) |

### Results
| ID | Spec |
| --- | --- |
| RS-001 | [Results grid](results/RS-001-grid.md) |
| RS-002 | [Copy and save results](results/RS-002-copy-save.md) |
| RS-003 | [Results to text and to file](results/RS-003-text-file.md) |
| RS-004 | [Messages tab](results/RS-004-messages.md) |

### Phase 2
| ID | Spec |
| --- | --- |
| P2-001 | [Execution plans](phase2/P2-001-execution-plans.md) |
| P2-002 | [Activity Monitor](phase2/P2-002-activity-monitor.md) |
| P2-003 | [Template Browser](phase2/P2-003-template-browser.md) |
| P2-004 | [Registered Servers](phase2/P2-004-registered-servers.md) |
| P2-005 | [Solutions and projects](phase2/P2-005-solutions.md) |
| P2-006 | [Find and Replace](phase2/P2-006-find-replace.md) |
| P2-007 | [Code snippets](phase2/P2-007-snippets.md) |
| P2-008 | [SQLCMD mode](phase2/P2-008-sqlcmd-mode.md) |
| P2-009 | [Import Flat File wizard](phase2/P2-009-import-flat-file.md) |
| P2-010 | [Import and Export Data wizard (flat files)](phase2/P2-010-import-export-wizard.md) |
| P2-011 | [Back Up Database](phase2/P2-011-backup.md) |
| P2-012 | [Restore Database](phase2/P2-012-restore.md) |
| P2-013 | [SQL Server Agent node](phase2/P2-013-agent.md) |
| P2-014 | [XEvent Profiler](phase2/P2-014-xevent-profiler.md) |
| P2-015 | [Query Store reports](phase2/P2-015-query-store.md) |
| P2-016 | [Standard reports](phase2/P2-016-standard-reports.md) |
| P2-017 | [Modern connection dialog](phase2/P2-017-modern-connection-dialog.md) |
| P2-018 | [SQL formatter](phase2/P2-018-sql-formatter.md) |
