# Working on TSDM

Read the linked sections in the [spec index](docs/README.md) and the matching
reference captures before changing behavior. Specs take precedence over intuition.
Use TSDM branding in UI text and original icons throughout the product.
Put user-visible text in ResX resources, with its `pt-BR` translation, and follow [ADR-0002](docs/decisions/ADR-0002-localization.md).

## Stack and layout

[ADR-0001](docs/decisions/ADR-0001-stack.md) selects C# and .NET 10 LTS,
Avalonia 12, Dock.Avalonia, AvaloniaEdit, Microsoft.Data.SqlClient 7.x and SMO.
Pin product and test dependencies centrally in Directory.Packages.props.
Linux uses Avalonia's default X11 backend (XWayland on Wayland desktops).
Set TSDM_NATIVE_WAYLAND=1 to opt into native Wayland pending F-16.
The main window draws its own title bar; set TSDM_NATIVE_TITLEBAR=1 to keep the desktop's.

- src/Tsdm.App contains Avalonia views, bindings and command calls.
- src/Tsdm.Core contains commands, settings and models, free of UI and database types.
- src/Tsdm.Data owns the SqlClient session and driver layer.
- src/Tsdm.Scripting owns SMO integration.
- tests contains source-project unit tests, Tsdm.UiTests (Avalonia.Headless)
  and Tsdm.IntegrationTests (Docker SQL Server). Add projects as features land.
- spikes contains standalone experiments. Product projects must be independent of them.

## Commands

Run from the repository root using the .NET 10 SDK.

    dotnet build -warnaserror
    dotnet test
    dotnet format --verify-no-changes
    dotnet run --project src/Tsdm.App

For the existing SQL fixtures, export MSSQL_SA_PASSWORD with a strong test
password, then run:

    docker compose -f spikes/f01/compose.yaml up -d sql2017 sql2022 sql2025

For the Strict TLS tests, also follow
[Strict TLS fixtures](spikes/f01/README.md#strict-tls-fixtures).

## Contributions

Follow the [issue workflow](docs/agent-workflow.md). Claim one eligible issue,
post the plan and branch from current main as issue/<number>-<key>-<short-slug>.
Prefix commits with the backlog key (for example, F-02: create solution layout).
Open a ready-for-review PR against main titled [<KEY>] <issue title>, linking the
issue, tests, manual checks and UI screenshots. The owner reviews and merges.

## Images in issues and PRs

The repository is private, so `raw.githubusercontent.com` links don't render for viewers.
- Commit images under `docs/screenshots/` and link them with a root-relative GitHub path `blob` URL,
  pinned to the commit SHA, ending in `?raw=true`:
  `![F-02 dark](/caioxcezar/TSDM/blob/<commit-sha>/docs/screenshots/F-02-dark.png?raw=true)`
- Never use `raw.githubusercontent.com` links.
- Use the SHA of a commit that is already pushed; a branch name breaks once the branch is deleted.
- When capturing screenshots with a standalone Avalonia `HeadlessUnitTestSession` harness,
  call `Environment.Exit(0)` right after saving the PNGs and run it under `timeout`;
  likewise bound X11 smoke launches with `timeout` and stop all background tasks before finishing.