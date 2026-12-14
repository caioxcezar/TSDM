# Out of scope

One line each. Anything here is intentionally not specified and gets no menu entry, toolbar
button or tree node in TSDM unless a later decision moves it into a phase.

## Other server types
- Integration Services (packages, catalogs node, deployment wizards): different product, no Linux client stack.
- Analysis Services (MDX, DMX, XMLA, DAX editors, cube browsing): different protocol and server type.
- Reporting Services (report server connection and management): different server type.
- Azure Storage connection type in Object Explorer: Azure-only.

## AI and cloud-only features
- Copilot / AI chat, inline AI code completions, query hint recommendation tool: explicitly excluded.
- Azure sign-in account manager, subscription browsing in the connection dialog, firewall-rule dialog: Azure-only.
- Azure SQL-only pages (service level objective, elastic pools, geo-replication, Managed Instance link, Fabric portal links).
- Azure Synapse / dedicated SQL pool scripting targets.
- Backup to URL and restore from URL (blob storage).
- Deploy Database to cloud, data-tier application (dacpac/bacpac) wizards.

## Version 22 additions not carried over
- Git menu and source-control integration, including the status-bar repository picker.
- Extensions menu and marketplace.
- Start window (version 22 startup choice that opens a launcher dialog).
- Manage Preview Features (Tools menu).
- Database DevOps workload: SQL database projects, schema compare, publish profiles.
- Saving import/export runs as integration-services packages (P2-010 runs only).
- Sign-in account picker in the title bar.

## Installer and product plumbing
- Visual Studio Installer, workloads, components, offline layouts, update channels, command-line install parameters.
- Telemetry, customer experience program, feedback hub, "report a problem".
- Extensions / VSIX marketplace.
- Language packs for the IDE (TSDM uses its own localization system).
- Import/export of the reference app's settings files.

## Windows-only features with no Linux meaning
- PowerShell integration ("Start PowerShell" on nodes, module options).
- SQL Server Profiler (trace GUI) and Database Engine Tuning Advisor launchers.
- WMI-based service control (Start/Stop/Restart/Pause of the engine service from the tree) and service state badges via WMI.
- Named pipes and shared memory network protocols; LocalDB.
- Windows registry file-extension association UI.
- Tape devices in backup/restore.
- Server proxy account, processor/I-O affinity masks editing, Windows fibers option (shown read-only at most).
- Windows principal picker ("Select User or Group") when creating logins; replaced by a plain text field.
- Built-in web browser window and Dynamic Help.

## Designers and legacy tools
- Database Diagrams designer.
- Query Designer and View Designer (graphical query building).
- T-SQL debugger (removed from the reference app as well).
- Maintenance Plans designer and Toolbox.
- Policy-Based Management, Facets, Data Collection, Resource Governor UI.
- Replication (publications, subscriptions, monitor, conflict viewer).
- Always On availability groups dashboards and wizards, database mirroring and log shipping pages.
- Full-text catalog and index dialogs.
- Service Broker, PolyBase, External Resources management dialogs (nodes may be listed read-only; no dialogs).
- Central Management Servers (multi-server query fan-out) beyond what P2-004 states.
- Spatial results tab.
- XML editor with schema IntelliSense, XML-specific outlining.
- Custom reports (`.rdl`) and the report viewer runtime; only the built-in reports in P2-016 are considered.
- Source control (Git) integration and database projects (DevOps workload).
- Customize dialog for rearranging menus and toolbars (toolbar show/hide is in scope, see SH-002).
- External Tools menu configuration.
- Vulnerability assessment, data classification, Always Encrypted wizards, dynamic data masking UI.

## Linux adaptations instead of exclusion
These Windows behaviors matter and are *replaced*, not dropped. Each has a "Linux adaptation"
section in the named spec.

| Windows behavior | TSDM equivalent | Spec |
| --- | --- | --- |
| Windows Authentication (SSPI) | Kerberos via the user's ticket cache (`kinit`); Windows test builds keep SSPI with the signed-in account (C-18) | DLG-001 |
| Entra integrated sign-in via OS broker | Entra interactive sign-in in the system browser, or device code | DLG-001 |
| Password storage in user profile | Secret Service keyring | DLG-001 |
| Settings in registry / user profile | Files under `$XDG_CONFIG_HOME/tsdm` | DLG-010 |
| `Alt+Break` to cancel | `Alt+Pause` plus an extra default binding | SH-007 |
| Windows file dialogs and paths | Native/portal file chooser; server paths shown as the server reports them | DLG-005, P2-011 |
| CRLF line endings by default | Preserve existing; new files configurable | QE-001 |
