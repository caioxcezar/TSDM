# TSDM

**Transactional SQL Database Management.** A desktop tool for administering SQL Server databases
and writing T-SQL, built for Linux first and also available for Windows.

[![CI](https://github.com/caioxcezar/TSDM/actions/workflows/ci.yml/badge.svg)](https://github.com/caioxcezar/TSDM/actions/workflows/ci.yml)
[![License: GPL v3](https://img.shields.io/badge/license-GPL--3.0--or--later-blue.svg)](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/S-39-dark.png">
  <img alt="The TSDM main window with Object Explorer, a query editor and the toolbars"
       src="docs/screenshots/S-39-light.png">
</picture>

## Features

- **Object Explorer.** Browse servers, databases, tables, views, programmability, security,
  SQL Server Agent and XEvent Profiler nodes. Filter, refresh, script objects and open a
  details view.
- **Query editor.** Syntax highlighting, IntelliSense, a T-SQL formatter with `.editorconfig`
  overrides, snippets and Surround With, templates, SQLCMD mode, bookmarks, Quick Find and
  Find in Files with regular expressions, and auto-recovery of unsaved files.
- **Execution.** Run all or a selection, cancel, set timeouts, run multi-server queries against
  a registered server group, and show client statistics.
- **Results.** Grid and text results, messages, copy with headers, and save to CSV or text
  files.
- **Execution plans.** Estimated and actual plans, operator properties, plan comparison,
  Live Query Statistics, and opening and saving `.sqlplan` files.
- **Monitoring and tuning.** Activity Monitor, XEvent Profiler with a live event viewer,
  Query Store reports with plan forcing, and the standard server and database reports.
- **Administration.** Server, database, table and login properties; New Database; permissions;
  Back Up and Restore Database; SQL Server Agent jobs, schedules, alerts, operators and proxies.
- **Designers and wizards.** Table Designer with change scripts, Generate Scripts (SMO),
  Import Flat File, and the Import and Export Data wizard.
- **Workspace.** Dockable, floating and auto-hide tool windows, Registered Servers, Solution
  Explorer projects, rebindable keyboard shortcuts, feature search, 13 color themes and
  extra-contrast editor colors.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/P-05-sqlplan-dark.png">
  <img alt="An execution plan opened from a .sqlplan file, with the Properties window"
       src="docs/screenshots/P-05-sqlplan-light.png">
</picture>

## Supported servers

TSDM connects to the SQL Server database engine over TDS with Microsoft.Data.SqlClient.
It is tested against SQL Server 2017, 2022 and 2025 on Linux containers.

| Authentication | Notes |
| --- | --- |
| SQL Server Authentication | Login and password. |
| Kerberos Authentication | Uses the ticket in your default credential cache (`kinit` first). |
| Microsoft Entra ID | Interactive with MFA, Password, Service Principal, Managed Identity and Default. |

Encryption can be Mandatory, Optional or Strict (TDS 8.0, SQL Server 2022 and later).
Integration Services, Analysis Services and Reporting Services are not supported. See
[out of scope](docs/out-of-scope.md) for the full list.

## Install

Download the latest build from [Releases](https://github.com/caioxcezar/TSDM/releases/latest).
Both packages bundle the .NET 10 runtime, so nothing else needs to be installed.
Each release lists SHA-256 checksums for its files.

**Linux (x86-64)**

```sh
chmod +x TSDM-<version>-x86_64.AppImage
./TSDM-<version>-x86_64.AppImage
```

On systems without FUSE, run it with `--appimage-extract-and-run`. The AppImage includes the
desktop entry, icon and MIME type for an AppImage integrator to register.

**Windows (x64)**

Extract `TSDM-<version>-win-x64.zip` and run `TSDM\TSDM.exe`. Keep the `Themes` folder next to
the executable.

Both packages check GitHub Releases for a newer version shortly after startup. Turn this off in
**Tools ▸ Options ▸ Environment ▸ General**.

## Getting started

1. Choose **File ▸ Connect Object Explorer**.
2. Enter the server name (for example `localhost,1433`), choose an authentication method and
   connect.
3. Press **Ctrl+N** to open a query editor, type T-SQL and press **F5** to run it.

Select a T-SQL keyword and press **F1** to look it up in the online reference. **Help ▸ About
TSDM ▸ Copy Info** copies version details for bug reports.

### Command line

```text
tsdm [-S server] [-d database] [-U username] [-A SqlPassword|Kerberos|EntraInteractive]
     [-nosplash] [file ...] [-log [filename]]
```

Files can be separated by spaces or commas. `-log` writes an activity log. Run with `--help` for
the usage summary.

## Configuration

Settings are edited in **Tools ▸ Options**, which can also open them as JSON. TSDM stores its
files in XDG directories, using these defaults when the variables are not set:

| Contents | Location |
| --- | --- |
| Settings and window layout | `$XDG_CONFIG_HOME/tsdm` (`~/.config/tsdm`) |
| Snippets and other user data | `$XDG_DATA_HOME/tsdm` (`~/.local/share/tsdm`) |
| Caches | `$XDG_CACHE_HOME/tsdm` (`~/.cache/tsdm`) |
| Logs and state | `$XDG_STATE_HOME/tsdm` (`~/.local/state/tsdm`) |

Environment variables:

| Variable | Effect |
| --- | --- |
| `TSDM_NATIVE_WAYLAND=1` | Use native Wayland instead of X11/XWayland (experimental). |
| `TSDM_NATIVE_TITLEBAR=1` | Keep the desktop's title bar instead of TSDM's own. |
| `TSDM_ENTRA_CLIENT_ID`, `TSDM_ENTRA_TENANT` | Use your own Entra app registration for sign-in. |

## Known limitations

- On Linux, TSDM runs on X11, or XWayland on Wayland desktops. Native Wayland is opt-in until
  [F-16](https://github.com/caioxcezar/TSDM/issues/22) is resolved.
- Orca does not yet announce focus changes
  ([#320](https://github.com/caioxcezar/TSDM/issues/320)).
- Release packages are x86-64 only.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). From the
repository root:

```sh
dotnet build -warnaserror
dotnet test
dotnet format --verify-no-changes
dotnet run --project src/Tsdm.App
```

Integration tests need Docker and the SQL Server fixtures:

```sh
export MSSQL_SA_PASSWORD='<a strong test password>'
docker compose -f spikes/f01/compose.yaml up -d sql2017 sql2022 sql2025
```

`bash scripts/ci/check.sh all` runs the full Linux CI suite in a container. To build the
release packages, see [Linux AppImage](packaging/linux/README.md) and
[Windows portable ZIP](packaging/windows/README.md).

### Repository layout

| Path | Contents |
| --- | --- |
| `src/Tsdm.App` | Avalonia views, bindings and command calls |
| `src/Tsdm.Core` | Commands, settings and models, with no UI or database types |
| `src/Tsdm.Data` | SqlClient session and driver layer |
| `src/Tsdm.Scripting` | SMO integration |
| `tests/` | Unit, headless UI (Avalonia.Headless) and Docker integration tests |
| `packaging/` | AppImage and Windows portable build scripts |
| `docs/` | Behavior specs, decisions and screenshots |

The stack is C# on .NET 10 with Avalonia 12, Dock.Avalonia, AvaloniaEdit,
Microsoft.Data.SqlClient and SMO ([ADR-0001](docs/decisions/ADR-0001-stack.md)).

## Documentation

- [Specification index](docs/README.md): how every window, dialog and command behaves
- [Architecture decisions](docs/decisions/)
- [Backlog](docs/backlog.md) and [issue map](docs/issue-map.md)
- [Glossary](docs/glossary.md) and [open questions](docs/open-questions.md)

## Contributing

Read [AGENTS.md](AGENTS.md) and the [issue workflow](docs/agent-workflow.md). They apply to
human and AI contributors alike. In short: claim an issue, branch as
`issue/<number>-<key>-<slug>`, follow the linked specs, add tests, and open a pull request
against `main`.

## License

TSDM is free software: you can redistribute it and modify it under the terms of the
[GNU General Public License](LICENSE), version 3 or (at your option) any later version.
It is distributed without any warranty. Third-party components keep their own licenses.
