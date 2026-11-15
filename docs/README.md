# TSDM specification index

TSDM (Transactional SQL Database Management) is a Linux desktop application for administering and
querying SQL Server–compatible database engines. These documents specify its user interface and
behavior. They are modeled on the documented behavior of an existing Windows administration tool,
called **the reference app** throughout (current major version: 22).

This folder contains documentation only. No code. A later step turns `backlog.md` into issues.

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

## Source snapshot

- Documentation repository `MicrosoftDocs/sql-docs`, folder `docs/ssms`, at commit `cddb8a6`
  (10 Feb 2025). This is the last commit that contains the tool's documentation; it was moved to
  a non-public repository the next day. It describes versions 20 and 21.
- The live site `https://learn.microsoft.com/ssms/` was consulted in November 2026 for version 22
  differences (release notes, connection quickstart, login page, shortcuts page).
- A few dialog reference pages live outside `docs/ssms` in the same repository (database, server,
  login, table properties; backup/restore; Activity Monitor). They are listed in `coverage.md`.

Because the bulk of the source predates version 22, anything that changed in 22 and is only
known from release notes is flagged in `open-questions.md`.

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
| P2-010 | [Export data to flat file](phase2/P2-010-export-flat-file.md) |
| P2-011 | [Back Up Database](phase2/P2-011-backup.md) |
| P2-012 | [Restore Database](phase2/P2-012-restore.md) |
| P2-013 | [Agent node](phase2/P2-013-agent.md) |
| P2-014 | [XEvent Profiler](phase2/P2-014-xevent-profiler.md) |
| P2-015 | [Query Store reports](phase2/P2-015-query-store.md) |
| P2-016 | [Standard reports](phase2/P2-016-standard-reports.md) |
