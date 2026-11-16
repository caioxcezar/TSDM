# Task: Write a UI/feature specification for TSDM, a Linux clone of SQL Server Management Studio (SSMS)

## Project
- **Name:** TSDM (Transactional SQL Database Management)
- **Project folder:** `TSDM/` (the current working directory). All paths below are relative to it.

## Goal
Research the official SSMS documentation and write a detailed specification of its user
interface and behavior, so that TSDM, a Linux desktop app, can be built that looks and works
almost exactly like SSMS (current version, SSMS 22).

**You are NOT writing code.** Your output is documentation only. Another agent will read
your docs later and turn them into GitHub issues, so every spec must be concrete,
unambiguous, and easy to split into tasks.

## Sources (in priority order)
1. **The documentation source repo** — clone it rather than scraping web pages, because
   the Markdown is complete and the screenshots are included:
   ```bash
   git clone --depth 1 --filter=blob:none --sparse https://github.com/MicrosoftDocs/sql-docs.git research/sql-docs
   cd research/sql-docs && git sparse-checkout set docs/ssms docs/relational-databases/performance docs/relational-databases/extended-events
   ```
   If the SSMS docs are not under `docs/ssms`, search the repo (`grep -ril "management studio" docs | head`)
   and adjust the sparse checkout.
2. **The live site**, for anything missing from the repo: https://learn.microsoft.com/ssms/
3. **Screenshots** in the repo (`media/` folders): open them with the Read tool and describe
   the layout precisely (positions, control types, labels, grouping, order). These are the
   best evidence of what the UI actually looks like.

Keep everything you download in `research/` (do not commit it). Use the docs as the source
of truth; when they don't specify something, mark it `UNSPECIFIED` with your best guess,
instead of inventing it silently.

## Legal / originality rules
- Write all descriptions in your own words. Do not paste paragraphs of Microsoft's text.
- Do not copy screenshots, icons or logos into `docs/`. Describe them instead
  (e.g. "yellow cylinder icon = database"). TSDM will use its own original icons.
- Do not use the names "SSMS", "SQL Server Management Studio" or Microsoft branding in TSDM's
  UI text. In the specs, call the product **TSDM** and the original "the reference app".
  Window titles, About box, etc. use "TSDM" (e.g. title bar: `TSDM - <server> - <file>`).
- Every spec page lists the source URLs (learn.microsoft.com links) it was based on.

## Scope
**Phase 1 (MVP), document in full detail:**
- Main window shell: title bar, menu bar (every top-level menu and every item), standard
  toolbar and SQL Editor toolbar, status bar, docking/tabbed window system, start page/empty state
- Connect to Server dialog (all fields, options tab, auth types, encryption/trust cert, recent servers)
- Object Explorer: tree hierarchy (server → databases → tables → columns/keys/indexes/…,
  views, programmability, security, server objects, etc.), icons per node type, context menus
  per node type, filter, refresh, "Script as…", "Select Top 1000 Rows", "Edit Top 200 Rows"
- Query Editor: tabs, tab naming, syntax highlighting, IntelliSense, execute / execute selection
  / cancel / parse, database dropdown, results to grid/text/file, messages tab, multiple
  result sets, status bar info (server, user, db, elapsed time, row count)
- Results grid: selection, copy / copy with headers, save results as, column resize, NULL display
- Object Explorer Details window
- Properties dialogs for server, database, table, login (page list on the left, pages on the right)
- Table designer and "New Database" dialog
- Generate Scripts wizard
- Tools → Options (every page relevant to the items above)
- Keyboard shortcuts (complete table, default scheme)

**Phase 2, document at medium detail:**
Execution plans (estimated/actual, graphical plan viewer, operator tooltips, properties),
Activity Monitor, Template Browser, Registered Servers, Solution/Project files, Find & Replace,
code snippets, SQLCMD mode, Import/Export flat file wizards, backup/restore dialogs,
SQL Server Agent node, XEvent Profiler, Query Store reports, standard reports.

**Out of scope (list them in `docs/out-of-scope.md` with one line each):**
SSIS, SSAS, SSRS, Copilot/AI features, Azure-only features, Visual Studio Installer, and anything Windows-only
that has no Linux meaning. For Windows-specific behavior that does matter (e.g. Windows
Authentication), write a **"Linux adaptation"** note proposing the equivalent (e.g. Kerberos
via `kinit`, or Microsoft Entra ID).

## Output structure
Create this in `docs/`:
```
docs/
  README.md              # index: links to every spec, glossary, how specs are organized
  glossary.md
  out-of-scope.md
  open-questions.md      # everything marked UNSPECIFIED, collected in one place
  coverage.md            # checklist: every doc page you read → which spec covers it
  shell/                 # main window, menus, toolbars, status bar, docking
  dialogs/               # connect dialog, properties dialogs, wizards, options
  object-explorer/
  query-editor/
  results/
  phase2/
  backlog.md             # proposed issue list (see below)
```

## Template for every spec file
Each feature file must use these headings, in this order:

1. **ID & name** — stable ID like `QE-003 Execute query`. IDs never change once assigned.
2. **Purpose** — 1–3 sentences.
3. **Phase** — 1 or 2. **Priority** — must / should / could.
4. **Layout** — where it lives and what it looks like. Use an ASCII wireframe for every window
   and dialog, with approximate sizes and the exact order of controls.
5. **Controls** — table: control | type (button, combo, checkbox, tree, grid…) | label text |
   default value | enabled when | behavior.
6. **Menus & context menus** — exact items, order, separators, submenus, shortcuts.
7. **Behavior** — step-by-step flows, including errors, empty states, long-running operations,
   and cancel.
8. **Keyboard shortcuts**
9. **SQL it runs** — when the feature reads metadata or generates scripts, describe what it
   queries (e.g. `sys.databases`, `sys.objects`) and the shape of the generated T-SQL.
10. **Linux adaptation** — only if needed.
11. **Acceptance criteria** — a checklist of testable statements ("Pressing F5 with no selection
    runs the whole editor contents").
12. **Dependencies** — IDs of specs this depends on.
13. **Sources** — URLs.

## backlog.md
At the end, write a proposed issue list grouped by epic (Shell, Connection, Object Explorer,
Query Editor, Results, Dialogs, Phase 2). Each row: issue title | spec ID(s) | phase |
priority | depends on | size (S/M/L). Each issue should be small enough for one pull request
(roughly ≤ 1–2 days of work); split anything larger. Do not create the issues on GitHub;
another agent will do that.

## How to work
1. Clone the repo and build `coverage.md` first: list every SSMS doc page, then decide which
   are in Phase 1, Phase 2 or out of scope.
2. Write `docs/README.md` and the empty folder structure.
3. Write the specs one area at a time, starting with the shell and the Connect dialog,
   then Object Explorer, Query Editor, Results, Dialogs, then Phase 2.
4. After each area, update `coverage.md` and `open-questions.md`, then commit with a
   message like `docs: object explorer specs`.
5. Finish with `backlog.md`, then review: every Phase 1 item in `coverage.md` has a spec,
   every spec has acceptance criteria and sources, every ID in `backlog.md` exists.

This is a long task. Work through it without stopping to ask unless something blocks you;
record doubts in `open-questions.md` and keep going. When finished, print a short summary:
number of specs, number of proposed issues, and the top open questions.