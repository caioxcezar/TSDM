# Coverage

Every documentation page and screenshot considered for these specs, and where it landed. Second
pass: 16 Nov 2026.

## How to read this file

- **Phase**: `1` = feeds a Phase 1 spec, `2` = feeds a Phase 2 spec, `out` = out of scope
  (see [out-of-scope.md](out-of-scope.md)).
- **Spec**: the spec ID(s) that cover the page. `—` means none.
- **Read** says how closely the page was read:
  - `full`: the whole page was read and its facts are used in the spec.
  - `outline`: headings, field names and tables were read; body text was skimmed.
  - `title`: only classified by title and path; its details are **not** reflected in any spec.

Second-pass rule (project decision): every page mapped to a Phase 1 spec is now read in full.
Phase 2 and out-of-scope pages keep their status, except the Agent pages read for P2-013.

## Source set

- Repository `MicrosoftDocs/sql-docs`, commit `cddb8a6` (10 Feb 2025), folder `docs/ssms`:
  **498 pages** (version 20/21 documentation).
- Pages elsewhere in the same repository: dialog references (database, server, login, table),
  backup/restore, Activity Monitor, performance, Extended Events, and the 33 Import and Export
  Wizard pages.
- The live site `https://learn.microsoft.com/ssms/` (version 22): the table of contents (557
  entries, saved as `research/live/toc.txt`) was compared with the snapshot; the 24 pages below
  were downloaded to `research/live/`.
- 30 screenshots and animations of version 22 in `research/screenshots/` (supplied by the project
  owner) plus about 30 repository screenshots.

Paths map to URLs as `https://learn.microsoft.com/ssms/<path>`.

## Totals for `docs/ssms`

| | Pages | (first pass) |
| --- | --- | --- |
| Phase 1 | 89 | 89 |
| Phase 2 | 215 | 215 |
| Out of scope | 194 | 194 |
| Read in full | 113 | 50 |
| Read as outline | 19 | 17 |
| Classified by title only | 366 | 431 |

Every Phase 1 page: read in full (89 of 89).

## Phase 1 checklist

Every Phase 1 scope item from the brief, and the spec that covers it.

| Scope item | Spec(s) | Covered |
| --- | --- | --- |
| Main window shell, title bar, empty state | SH-001 | ✓ |
| Menu bar, every menu and item | SH-002 | ✓ (captured from version 22.12, `reference-captures/menus.md`) |
| Standard toolbar, SQL Editor toolbar | SH-003, SH-004 | ✓ |
| Status bar | SH-005, QE-007 | ✓ |
| Docking / tabbed window system | SH-006 | ✓ |
| Connect to Server dialog | DLG-001 | ✓ |
| Object Explorer tree, icons, context menus, filter, refresh | OE-001…OE-005 | ✓ |
| Script as…, Select Top 1000, Edit Top 200 | OE-006, OE-007 | ✓ |
| Query editor: tabs, naming, coloring, IntelliSense, execute/cancel/parse, database dropdown | QE-001…QE-005 | ✓ |
| Results to grid/text/file, messages, multiple result sets, status info | QE-006, QE-007, RS-003, RS-004 | ✓ |
| Results grid: selection, copy, save, resize, NULL | RS-001, RS-002 | ✓ |
| Object Explorer Details | OE-008 | ✓ |
| Properties dialogs: server, database, table, login | DLG-002, DLG-003, DLG-004, DLG-006, DLG-007 | ✓ |
| Table designer, New Database | DLG-008, DLG-005 | ✓ |
| Generate Scripts wizard | DLG-009 | ✓ |
| Tools → Options | DLG-010 | ✓ |
| Keyboard shortcuts | SH-007 | ✓ |

## Pages in `docs/ssms`


### `(root)` (25 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `add-an-external-tool-to-the-tools-menu-sql-server-management-studio` | Add an External Tool to the Tools Menu | out | — | title |
| `administer-servers-with-sql-server-management-studio` | Administer servers with the reference app | 1 | OE-001 | full |
| `build-database-projects-by-using-sql-server-management-studio` | Build Database Projects | out | — | title |
| `configure-login-auditing-sql-server-management-studio` | Configure login auditing | 1 | DLG-003 | full |
| `configure-wmi-to-show-server-status-in-sql-server-tools` | Configure WMI to Show Server Status in SQL Server Tools | out | — (noted in OE-003) | title |
| `customize-menus-and-shortcut-keys` | Customize Menus and Shortcut Keys | 1 | SH-007, SH-002 | full |
| `download-sql-server-management-studio-ssms` | Download the reference app | out | — | title |
| `general-user-interface-elements` | General User Interface Elements | 1 | SH-006, SH-001 | full |
| `install-extensions-in-sql-server-management-studio-ssms` | Install extensions in the reference app | out | — | title |
| `install-other-languages` | Install non-English language versions | out | — | title |
| `properties-window-management-studio` | Properties Window (Management Studio) | 1 | SH-008, DLG-002 | full |
| `property-pages-in-sql-server-management-studio` | Property Pages in the reference app | 1 | SH-008, DLG-002 | full |
| `release-notes-ssms` | Release notes for (the reference app) | out | — | title |
| `sql-server-management-studio-keyboard-shortcuts` | the reference app keyboard shortcuts | 1 | SH-007 | full |
| `sql-server-management-studio-ssms` | the reference app | 1 | SH-001 | full |
| `sql-server-management-studio-telemetry-ssms` | Usage and Diagnostic Data | out | — | title |
| `sql-server-management-studio-web-browser` | Web Browser | out | — | title |
| `ssms-utility` | the reference app Utility | 1 | SH-001 | full |
| `support-policy` | the reference app support policy | out | — | title |
| `the-sql-server-management-studio-environment` | The the reference app Environment | 1 | SH-006, SH-001 | full |
| `tool-windows-in-sql-server-management-studio` | Tool Windows in the reference app | 1 | SH-006, SH-001 | full |
| `understand-sql-server-management-studio-windows-management` | Understand the reference app Windows Management | 1 | SH-006, SH-001 | full |
| `use-of-sql-server-features-and-capabilities-wwi-oltp` | Arguments for External Tools | out | — | title |
| `use-the-toolbox` | Use the Toolbox | out | — | title |
| `user-assistance-in-sql-server-management-studio` | User Assistance in the reference app | out | — | title |

### `agent` (156 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `agent/alert-properties-history-page` | Alert Properties (History Page) | 2 | P2-013 | title |
| `agent/alert-properties-new-alert-general-page` | Alert Properties - New Alert (General Page) | 2 | P2-013 | full |
| `agent/alert-properties-new-alert-options-page` | Alert Properties - New Alert (Options Page) | 2 | P2-013 | full |
| `agent/alert-properties-new-alert-response-page` | Alert Properties - New Alert (Response Page) | 2 | P2-013 | full |
| `agent/alerts` | Alerts | 2 | P2-013 | title |
| `agent/alerts-node-sql-server-agent-f1-help` | Alerts Node (SQL Server Agent F1 Help) | 2 | P2-013 | title |
| `agent/assign-a-job-to-a-job-category` | Assign a Job to a Job Category | 2 | P2-013 | title |
| `agent/assign-alerts-to-an-operator` | Assign Alerts to an Operator | 2 | P2-013 | title |
| `agent/automated-administration-across-an-enterprise` | Automated Administration Across an Enterprise | 2 | P2-013 | title |
| `agent/automated-administration-tasks-sql-server-agent` | Automated Administration Tasks (SQL Server Agent) | 2 | P2-013 | title |
| `agent/automatically-delete-a-job` | Automatically Delete a Job | 2 | P2-013 | title |
| `agent/autorestart-sql-server-agent-sql-server-management-studio` | Auto Restart SQL Server Agent | 2 | P2-013 | title |
| `agent/change-an-operator-s-availability` | Change an Operator's Availability | 2 | P2-013 | title |
| `agent/change-steps-of-a-sql-server-agent-master-job` | Change Steps of a SQL Server Agent Master Job | 2 | P2-013 | title |
| `agent/change-the-membership-of-a-job-category` | Change the Membership of a Job Category | 2 | P2-013 | title |
| `agent/change-the-scheduling-details-for-a-sql-server-agent-master-job` | Change the Scheduling Details for a Master Job | 2 | P2-013 | title |
| `agent/choose-the-right-sql-server-agent-service-account-for-multiserver-environments` | Choose the Agent Service Account for Multiserver Environments | 2 | P2-013 | title |
| `agent/clear-the-job-history-log` | Clear the Job History Log | 2 | P2-013 | title |
| `agent/configure-a-user-to-create-and-manage-sql-server-agent-jobs` | Configure a User to Create and Manage SQL Server Agent Jobs | 2 | P2-013 | title |
| `agent/configure-sql-server-agent` | Configure SQL Server Agent | 2 | P2-013 | title |
| `agent/configure-sql-server-agent-error-logs-general-page` | Configure Error Logs (General Page) | 2 | P2-013 | outline |
| `agent/create-a-cmdexec-job-step` | Create a CmdExec Job Step | 2 | P2-013 | title |
| `agent/create-a-job` | Create a SQL Server Agent Job in the reference app | 2 | P2-013 | outline |
| `agent/create-a-job-category` | Create a Job Category | 2 | P2-013 | title |
| `agent/create-a-multiserver-environment` | Create a multiserver environment | 2 | P2-013 | title |
| `agent/create-a-powershell-script-job-step` | Create a PowerShell Script Job Step | 2 | P2-013 | title |
| `agent/create-a-schedule` | Create a Schedule | 2 | P2-013 | title |
| `agent/create-a-sql-server-agent-master-job` | Create a SQL Server Agent Master Job | 2 | P2-013 | title |
| `agent/create-a-sql-server-agent-proxy` | Create a SQL Server Agent Proxy | 2 | P2-013 | title |
| `agent/create-a-transact-sql-job-step` | Create a Transact-SQL Job Step | 2 | P2-013 | outline |
| `agent/create-a-user-defined-event` | Create a User-Defined Event | 2 | P2-013 | title |
| `agent/create-a-wmi-event-alert` | Create a WMI Event Alert | 2 | P2-013 | title |
| `agent/create-an-activex-script-job-step` | Create an ActiveX Script Job Step | 2 | P2-013 | title |
| `agent/create-an-alert-using-an-error-number` | Create an Alert Using an Error Number | 2 | P2-013 | title |
| `agent/create-an-alert-using-severity-level` | Create an Alert Using Severity Level | 2 | P2-013 | title |
| `agent/create-an-analysis-services-job-step` | Create an Analysis Services Job Step | 2 | P2-013 | title |
| `agent/create-an-operator` | Create an Operator | 2 | P2-013 | title |
| `agent/create-and-attach-schedules-to-jobs` | Create and Attach Schedules to Jobs | 2 | P2-013 | outline |
| `agent/create-jobs` | Create Jobs | 2 | P2-013 | title |
| `agent/defect-a-target-server-from-a-master-server` | Defect a Target Server from a Master Server | 2 | P2-013 | title |
| `agent/defect-multiple-target-servers-from-a-master-server` | Defect Multiple Target Servers from a Master Server | 2 | P2-013 | title |
| `agent/define-the-response-to-an-alert-sql-server-management-studio` | Define the Response to an Alert | 2 | P2-013 | title |
| `agent/define-transact-sql-job-step-options` | Define Transact-SQL Job Step Options | 2 | P2-013 | title |
| `agent/delete-a-job-category` | Delete a Job Category | 2 | P2-013 | title |
| `agent/delete-a-job-step-log` | Delete a Job Step Log | 2 | P2-013 | title |
| `agent/delete-a-sql-server-agent-proxy` | Delete a SQL Server Agent Proxy | 2 | P2-013 | title |
| `agent/delete-an-alert` | Delete an Alert | 2 | P2-013 | title |
| `agent/delete-an-operator` | Delete an Operator | 2 | P2-013 | title |
| `agent/delete-jobs` | Delete Jobs | 2 | P2-013 | title |
| `agent/delete-one-or-more-jobs` | Delete One or More Jobs | 2 | P2-013 | title |
| `agent/delete-operator` | Delete Operator | 2 | P2-013 | title |
| `agent/designate-a-fail-safe-operator` | Designate a Fail-Safe Operator | 2 | P2-013 | title |
| `agent/designate-an-events-forwarding-server-sql-server-management-studio` | Designate an Events Forwarding Server | 2 | P2-013 | title |
| `agent/disable-or-enable-a-job` | Disable or Enable a Job | 2 | P2-013 | title |
| `agent/disable-or-reactivate-an-alert` | Disable or Reactivate an Alert | 2 | P2-013 | title |
| `agent/edit-an-alert` | Edit an Alert | 2 | P2-013 | title |
| `agent/edit-an-operator` | Edit an Operator | 2 | P2-013 | title |
| `agent/enlist-a-target-server-to-a-master-server` | Enlist a Target Server to a Master Server | 2 | P2-013 | title |
| `agent/force-a-target-server-to-poll-the-master-server` | Force a Target Server to Poll the Master Server | 2 | P2-013 | title |
| `agent/format-pager-addresses-for-alerts` | Format Pager Addresses for Alerts | 2 | P2-013 | title |
| `agent/give-others-ownership-of-a-job` | Give Others Ownership of a Job | 2 | P2-013 | title |
| `agent/handle-multiple-job-steps` | Handle Multiple Job Steps | 2 | P2-013 | title |
| `agent/implement-jobs` | Implement Jobs | 2 | P2-013 | title |
| `agent/implement-sql-server-agent-security` | Implement SQL Server Agent Security | 2 | P2-013 | title |
| `agent/job-activity-monitor` | Job Activity Monitor | 2 | P2-013 | full |
| `agent/job-categories-manage-job-categories` | Job Categories - Manage Job Categories | 2 | P2-013 | title |
| `agent/job-categories-properties-new-job-category` | Job Categories Properties - New Job Category | 2 | P2-013 | title |
| `agent/job-properties-new-job-alerts-page` | Job Properties - New Job (Alerts Page) | 2 | P2-013 | full |
| `agent/job-properties-new-job-general-page` | Job Properties - New Job (General Page) | 2 | P2-013 | full |
| `agent/job-properties-new-job-notifications-page` | Job Properties - New Job (Notifications Page) | 2 | P2-013 | full |
| `agent/job-properties-new-job-schedules-page` | Job Properties - New Job (Schedules Page) | 2 | P2-013 | full |
| `agent/job-properties-new-job-steps-page` | Job Properties - New Job (Steps Page) | 2 | P2-013 | full |
| `agent/job-properties-new-job-targets-page` | Job Properties - New Job (Targets Page) | 2 | P2-013 | full |
| `agent/job-step-properties-new-job-step-advanced-page` | New Job Step Properties (Advanced Page) | 2 | P2-013 | full |
| `agent/job-step-properties-new-job-step-general-page` | New Job Step Properties (General Page) | 2 | P2-013 | full |
| `agent/jobs-node-sql-server-agent-f1-help` | Jobs Node (SQL Server Agent F1 Help) | 2 | P2-013 | full |
| `agent/jobs-that-reference-a-schedule` | Jobs That Reference a Schedule | 2 | P2-013 | title |
| `agent/list-job-category-information` | List Job Category Information | 2 | P2-013 | title |
| `agent/make-a-master-server` | Make a master server | 2 | P2-013 | title |
| `agent/make-a-target-server` | Make a Target Server | 2 | P2-013 | title |
| `agent/manage-events` | Manage Events | 2 | P2-013 | title |
| `agent/manage-job-steps` | Manage Job Steps | 2 | P2-013 | title |
| `agent/manage-jobs-across-an-enterprise` | Manage Jobs Across an Enterprise | 2 | P2-013 | title |
| `agent/manage-schedules` | Manage Schedules | 2 | P2-013 | title |
| `agent/modify-a-job` | Modify a Job | 2 | P2-013 | title |
| `agent/modify-a-sql-server-agent-master-job` | Modify a SQL Server Agent Master Job | 2 | P2-013 | title |
| `agent/modify-a-sql-server-agent-proxy` | Modify a SQL Server Agent Proxy | 2 | P2-013 | title |
| `agent/modify-the-target-server-s-associated-with-a-sql-server-agent-master-job` | Modify Target Server Associated with Agent Master Job | 2 | P2-013 | title |
| `agent/modify-the-target-servers-for-a-job` | Modify the Target Servers for a Job | 2 | P2-013 | title |
| `agent/monitor-and-respond-to-events` | Monitor and Respond to Events | 2 | P2-013 | title |
| `agent/monitor-job-activity` | Monitor Job Activity | 2 | P2-013 | title |
| `agent/new-job-schedule-job-schedule-properties` | New Job Schedule - Job Schedule Properties | 2 | P2-013 | full |
| `agent/notify-an-operator-of-job-status` | Notify an Operator of Job Status | 2 | P2-013 | title |
| `agent/operator-properties-history-page` | Operator Properties (History Page) | 2 | P2-013 | title |
| `agent/operator-properties-new-operator-general-page` | New Operator Properties (General Page) | 2 | P2-013 | full |
| `agent/operator-properties-new-operator-notifications-page` | New Operator (Notifications Page) | 2 | P2-013 | full |
| `agent/operators` | Operators | 2 | P2-013 | title |
| `agent/operators-node-sql-server-agent-f1-help` | Operators Node (SQL Server Agent F1 Help) | 2 | P2-013 | title |
| `agent/organize-jobs` | Organize Jobs | 2 | P2-013 | title |
| `agent/pick-schedule-for-job` | Pick Schedule for Job | 2 | P2-013 | full |
| `agent/poll-servers` | Poll Servers | 2 | P2-013 | title |
| `agent/post-download-instructions` | Post Download Instructions | 2 | P2-013 | title |
| `agent/proxies-node-sql-server-agent-f1-help` | Proxies Node (SQL Server Agent F1 Help) | 2 | P2-013 | title |
| `agent/proxy-account-properties-new-proxy-account-general-page` | Proxy Account Properties - New Proxy Account (General Page) | 2 | P2-013 | full |
| `agent/proxy-account-properties-new-proxy-account-principals-tab` | New Proxy Account (Principals Tab) | 2 | P2-013 | title |
| `agent/proxy-account-properties-references-tab` | Proxy Account Properties (References Tab) | 2 | P2-013 | title |
| `agent/proxy-editor-add-principal` | Proxy Editor - Add Principal | 2 | P2-013 | title |
| `agent/recycle-sql-server-agent-error-logs` | Recycle SQL Server Agent Error Logs | 2 | P2-013 | title |
| `agent/remove-steps-from-a-sql-server-agent-master-job` | Remove Steps from a SQL Server Agent Master Job | 2 | P2-013 | title |
| `agent/rename-a-sql-server-agent-error-log-sql-server-management-studio` | Rename a SQL Server Agent Error Log | 2 | P2-013 | title |
| `agent/resize-the-job-history-log` | Resize the Job History Log | 2 | P2-013 | title |
| `agent/run-jobs` | Run Jobs | 2 | P2-013 | title |
| `agent/schedule-a-job` | Configure schedule for SQL Server Agent job | 2 | P2-013 | title |
| `agent/select-an-account-for-the-sql-server-agent-service` | Select an account for the SQL Server Agent service | 2 | P2-013 | title |
| `agent/send-sql-server-agent-error-messages` | Send SQL Server Agent Error Messages | 2 | P2-013 | title |
| `agent/set-cpu-idle-time-and-duration-sql-server-management-studio` | Set CPU Idle Time and Duration | 2 | P2-013 | title |
| `agent/set-encryption-options-on-target-servers` | Set Encryption Options on Target Servers | 2 | P2-013 | title |
| `agent/set-job-execution-shutdown-sql-server-management-studio` | Set Job Execution Shutdown | 2 | P2-013 | title |
| `agent/set-job-step-success-or-failure-flow` | Set job step success or failure flow with SQL Server Agent Jobs | 2 | P2-013 | title |
| `agent/set-service-startup-account-sql-server-agent-sql-server-configuration-manager` | Set the Service Startup Account | 2 | P2-013 | title |
| `agent/set-sql-server-alias-for-sql-server-agent-service-ssms` | Set a SQL Server Alias for the SQL Server Agent Service | 2 | P2-013 | title |
| `agent/set-sql-server-connection-for-sql-server-agent-service-ssms` | Set the SQL Server Connection for the SQL Server Agent Service | 2 | P2-013 | title |
| `agent/set-the-polling-interval-for-target-servers` | Set the Polling Interval for Target Servers | 2 | P2-013 | title |
| `agent/set-up-the-job-history-log` | Set Up the Job History Log | 2 | P2-013 | title |
| `agent/specify-a-target-server-s-location-sql-server-management-studio` | Specify a Target Server Location | 2 | P2-013 | title |
| `agent/specify-job-responses` | Specify Job Responses | 2 | P2-013 | title |
| `agent/sql-server-agent` | SQL Server Agent | 2 | P2-013 | full |
| `agent/sql-server-agent-error-log` | SQL Server Agent Error Log | 2 | P2-013 | title |
| `agent/sql-server-agent-f1-help` | SQL Server Agent F1 Help | 2 | P2-013 | title |
| `agent/sql-server-agent-fixed-database-roles` | SQL Server Agent fixed database roles | 2 | P2-013 | title |
| `agent/sql-server-agent-properties-advanced-page` | SQL Server Agent Properties (Advanced Page) | 2 | P2-013 | outline |
| `agent/sql-server-agent-properties-alert-system-page` | SQL Server Agent Properties (Alert System Page) | 2 | P2-013 | outline |
| `agent/sql-server-agent-properties-connection-page` | SQL Server Agent Properties (Connection Page) | 2 | P2-013 | outline |
| `agent/sql-server-agent-properties-general-page` | SQL Server Agent Properties (General Page) | 2 | P2-013 | outline |
| `agent/sql-server-agent-properties-history-page` | SQL Server Agent Properties (History Page) | 2 | P2-013 | outline |
| `agent/sql-server-agent-properties-job-system-page` | SQL Server Agent Properties (Job System Page) | 2 | P2-013 | outline |
| `agent/start-a-job` | Start a Job | 2 | P2-013 | outline |
| `agent/start-stop-or-pause-the-sql-server-agent-service` | Start, stop, or pause the SQL Server Agent service | 2 | P2-013 | title |
| `agent/stop-a-job` | Stop a Job | 2 | P2-013 | title |
| `agent/synchronize-target-server-clocks-sql-server-management-studio` | Synchronize Target Server Clocks | 2 | P2-013 | title |
| `agent/target-servers-download-instructions-tab` | Target Servers (Download Instructions Tab) | 2 | P2-013 | title |
| `agent/target-servers-target-server-status-tab` | Target Servers (Target Server Status Tab) | 2 | P2-013 | title |
| `agent/troubleshoot-multiserver-jobs-that-use-proxies` | Troubleshoot Multiserver Jobs That Use Proxies | 2 | P2-013 | title |
| `agent/tune-automated-administration-across-an-enterprise` | Tune Automated Administration Across an Enterprise | 2 | P2-013 | title |
| `agent/use-performance-objects` | Use Performance Objects | 2 | P2-013 | title |
| `agent/use-tokens-in-job-steps` | Use Tokens in Job Steps | 2 | P2-013 | title |
| `agent/view-a-job` | View a Job | 2 | P2-013 | title |
| `agent/view-information-about-an-alert` | View Information About an Alert | 2 | P2-013 | title |
| `agent/view-information-about-an-operator` | View Information About an Operator | 2 | P2-013 | title |
| `agent/view-job-activity` | View Job Activity | 2 | P2-013 | title |
| `agent/view-job-step-information` | View Job Step Information | 2 | P2-013 | title |
| `agent/view-or-modify-jobs` | View or Modify Jobs | 2 | P2-013 | title |
| `agent/view-sql-server-agent-error-log-sql-server-management-studio` | View SQL Server Agent Error Log | 2 | P2-013 | title |
| `agent/view-the-job-history` | View the Job History | 2 | P2-013 | full |
| `agent/write-execution-trace-messages-to-sql-server-agent-log-ssms` | Write Execution Trace Messages to SQL Server Agent Error Log | 2 | P2-013 | title |
| `agent/write-the-job-status-to-the-windows-application-log` | Write the Job Status to the Windows Application Log | 2 | P2-013 | title |

### `f1-help` (8 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `f1-help/connect-to-any-sql-server-component-from-sql-server-management-studio` | Connect to Any SQL Server Component | 1 | DLG-001 | full |
| `f1-help/connect-to-microsoft-azure-storage` | Connect to Microsoft Azure Storage | out | — | title |
| `f1-help/connect-to-server-additional-connection-parameters-page-database-engine` | Connect to Server (Additional Connection Parameters page) Database Engine | 1 | DLG-001 | full |
| `f1-help/connect-to-server-always-encrypted-page-database-engine` | Connect to Server (Always Encrypted page) - Database Engine | 1 | DLG-001 | full |
| `f1-help/connect-to-server-connection-properties-page-database-engine` | Connect to Server (Connection Properties) - Database Engine | 1 | DLG-001 | full |
| `f1-help/connect-to-server-login-page-database-engine` | Connect to Server (Login page) - Database Engine | 1 | DLG-001 | full |
| `f1-help/database-engine-query-editor-sql-server-management-studio` | the reference app Query Editor | 1 | QE-001, QE-003, SH-004 | full |
| `f1-help/f1-help-for-server-connections-sql-server-management-studio` | F1 Help for Server Connections | 1 | DLG-001 | full |

### `feedback-and-troubleshooting` (3 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `feedback-and-troubleshooting/customer-experience-improvement-program` | Customer Experience Improvement Program in the reference app | out | — | title |
| `feedback-and-troubleshooting/report-problem` | Report a Problem With the reference app | out | — | title |
| `feedback-and-troubleshooting/suggest-feature` | Suggest a Feature for the reference app | out | — | title |

### `includes` (3 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `includes/ssms-21-md` |  | out | — | title |
| `includes/ssms-encryption` |  | out | — | title |
| `includes/support` |  | out | — | title |

### `install` (13 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `install/channels-release` | Channels for the reference app 21 Preview | out | — | title |
| `install/command-line-parameters` | Use command-line parameters to install the reference app 21 Preview | out | — | title |
| `install/create-offline` | Create an offline installation of the reference app 21 Preview | out | — | title |
| `install/install` | Install the reference app 21 Preview | out | — | title |
| `install/local-help-content` | Install local help documentation for the reference app 21 Preview | out | — | title |
| `install/modify` | Modify the reference app 21 Preview | out | — | title |
| `install/repair` | Repair the reference app 21 Preview | out | — | title |
| `install/select-install-location` | Select installation locations for the reference app 21 Preview | out | — | title |
| `install/side-by-side` | Install the reference app versions side-by-side | out | — | title |
| `install/troubleshoot` | Troubleshoot installation and upgrade issues for the reference app | out | — | title |
| `install/uninstall` | Uninstall or remove the reference app 21 Preview | out | — | title |
| `install/update` | Update the reference app 21 Preview | out | — | title |
| `install/workload-component-ids` | Workload and component IDs for the reference app 21 Preview | out | — | title |

### `menu-help` (25 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `menu-help/about-sql-server-management-studio` | About the reference app | 1 | SH-002 | full |
| `menu-help/advanced-save-options` | Advanced Save Options | 1 | QE-001 | full |
| `menu-help/choose-toolbox-items-maintenance-tasks-page` | Choose Toolbox Items (Maintenance Tasks Page) | out | — (customization; toolbar list in SH-002) | title |
| `menu-help/customize-commands-page` | Customize (Commands Page) | out | — (customization; toolbar list in SH-002) | full |
| `menu-help/customize-toolbars-page` | Customize (Toolbars Page) | out | — (customization; toolbar list in SH-002) | full |
| `menu-help/external-tools` | External Tools | out | — (customization; toolbar list in SH-002) | title |
| `menu-help/open-with-new-file` | Open With (New File) | 1 | QE-001 | full |
| `menu-help/options-azure-services` | SQL Server Options page - Azure Services | out | — | title |
| `menu-help/options-designers-analysis-services-designers-general` | Options (Designers - Analysis Services Designers - General) | out | — | title |
| `menu-help/options-designers-maintenance-plans-page` | Options (Designers - Maintenance Plans Page) | out | — | title |
| `menu-help/options-designers-table-and-database-designers-page` | Options (Designers - Table and Database Designers Page) | 1 | DLG-010 | full |
| `menu-help/options-environment-fonts-and-colors-page` | Options (Environment - Fonts and Colors Page) | 1 | DLG-010 | full |
| `menu-help/options-environment-general-page` | Options (Environment - General Page) | 1 | DLG-010 | full |
| `menu-help/options-environment-help-general-page` | Options (Environment - Help - General Page) | out | — | title |
| `menu-help/options-environment-help-online-page` | Options (Environment - Help - Online Page) | out | — | title |
| `menu-help/options-environment-keyboard-page` | Options (Environment - Keyboard Page) | 1 | DLG-010 | full |
| `menu-help/options-environment-startup-page` | SQL Server Options page - Environment - Startup | 1 | DLG-010 | full |
| `menu-help/options-output-window-page` | the reference app Options page - Output Window | 1 | DLG-010 | full |
| `menu-help/options-query-execution` | the reference app Options page - Query Execution | 1 | QE-008, DLG-010 | full |
| `menu-help/options-sql-server-object-explorer-commands` | Options - SQL Server Object Explorer commands | 1 | DLG-010 | full |
| `menu-help/options-sql-server-object-explorer-scripting` | Options (SQL Server Object Explorer - Scripting) | 1 | DLG-010 | full |
| `menu-help/properties-window-f1-help-management-studio` | Properties Window F1 Help (Management Studio) | 1 | SH-008 | full |
| `menu-help/save-as` | Save As | 1 | QE-001 | full |
| `menu-help/save-changes` | Save Changes | 1 | QE-001 | full |
| `menu-help/sql-server-management-studio-menu-help` | the reference app Menu Help | 1 | SH-002 | full |

### `object` (17 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `object/add-a-custom-report-to-management-studio` | Add a Custom Report to Management Studio | out | — (custom reports; see P2-016) | title |
| `object/add-objects` | Add Objects | 1 | DLG-007 | full |
| `object/add-steps-to-a-sql-server-agent-master-job` | Add Steps to a SQL Server Agent Master Job | 2 | P2-013 | title |
| `object/browse-for-objects-object-explorer` | Browse for Objects (Object Explorer) | 1 | DLG-007 | full |
| `object/connect-to-an-instance-from-object-explorer` | Connect to a SQL Server or Azure SQL Database | 1 | OE-001, DLG-001 | full |
| `object/custom-reports-in-management-studio` | Custom Reports in Management Studio | out | — (custom reports; see P2-016) | title |
| `object/delete-objects` | Delete Objects | 1 | DLG-011 | full |
| `object/hide-system-objects-in-object-explorer` | Hide System Objects in Object Explorer | 1 | OE-001, DLG-010 | full |
| `object/manage-objects-by-using-object-explorer` | Manage objects by using Object Explorer | 1 | OE-001, OE-002 | full |
| `object/object-dependencies` | Object Dependencies | 1 | OE-004 | full |
| `object/object-explorer` | Object Explorer | 1 | OE-001, OE-002 | full |
| `object/object-explorer-details-pane` | Object Explorer Details Pane | 1 | OE-008 | full |
| `object/open-and-configure-object-explorer` | Open and Configure Object Explorer | 1 | OE-001, OE-002 | full |
| `object/select-object-types-object-explorer` | Select Object Types (Object Explorer) | 1 | DLG-007 | full |
| `object/select-objects-object-explorer` | Select Objects (Object Explorer) | 1 | DLG-007 | full |
| `object/unsuppress-run-custom-report-warnings` | Unsuppress Run Custom Report Warnings | out | — (custom reports; see P2-016) | title |
| `object/use-custom-reports-with-object-explorer-node-properties` | Use Custom Reports with Object Explorer Node Properties | out | — (custom reports; see P2-016) | title |

### `quickstarts` (5 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `quickstarts/ssms-connect` | Connect with the reference app | out | — (cloud targets; dialog facts reused in DLG-001) | title |
| `quickstarts/ssms-connect-query-azure-sql` | Connect and query Azure SQL Database or Azure SQL Managed Instance | out | — (cloud targets; dialog facts reused in DLG-001) | title |
| `quickstarts/ssms-connect-query-azure-synapse-analytics` | Connect and query a dedicated SQL pool in Azure Synapse Analytics | out | — (cloud targets; dialog facts reused in DLG-001) | title |
| `quickstarts/ssms-connect-query-sql-server` | Connect and query SQL Server using the reference app | out | — (cloud targets; dialog facts reused in DLG-001) | title |
| `quickstarts/ssms-connect-query-sql-server-azure-vm` | Connect and query SQL Server on Azure VM using the reference app | out | — (cloud targets; dialog facts reused in DLG-001) | title |

### `register-servers` (17 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `register-servers/change-a-server-s-registration-sql-server-management-studio` | Change a Server's Registration | 2 | P2-004 | title |
| `register-servers/change-the-name-of-registered-server-or-registered-server-group` | Change the Name of Registered Server or Server Group | 2 | P2-004 | title |
| `register-servers/connect-to-a-registered-server-sql-server-management-studio` | Connect to a Registered Server | 2 | P2-004 | title |
| `register-servers/create-a-central-management-server-and-server-group` | Create a Central Management Server | 2 | P2-004 (multi-server parts could/out) | title |
| `register-servers/create-a-new-registered-server-sql-server-management-studio` | Create a New Registered Server | 2 | P2-004 | title |
| `register-servers/create-or-edit-a-server-group-sql-server-management-studio` | Create or Edit a Server Group | 2 | P2-004 | title |
| `register-servers/disconnect-from-a-registered-server-sql-server-management-studio` | Disconnect from a Registered Server | 2 | P2-004 | title |
| `register-servers/execute-statements-against-multiple-servers-simultaneously` | Execute statements against multiple servers simultaneously | 2 | P2-004 (multi-server parts could/out) | title |
| `register-servers/export-registered-server-information-sql-server-management-studio` | Export Registered Server Information | 2 | P2-004 | outline |
| `register-servers/import-registered-server-information-sql-server-management-studio` | Import registered server information | 2 | P2-004 | title |
| `register-servers/move-a-registered-server-or-registered-server-group` | Move a Registered Server or Server Group | 2 | P2-004 | title |
| `register-servers/register-a-connected-server-sql-server-management-studio` | Register a Connected Server | 2 | P2-004 | title |
| `register-servers/register-servers` | Register Servers | 2 | P2-004 | outline |
| `register-servers/registered-servers-f1-help` | Registered Servers F1 Help | 2 | P2-004 | outline |
| `register-servers/remove-a-registered-server-sql-server-management-studio` | Remove a Registered Server | 2 | P2-004 | title |
| `register-servers/remove-a-server-group-sql-server-management-studio` | Remove a Server Group | 2 | P2-004 | title |
| `register-servers/view-registered-servers-in-sql-server-management-studio` | View Registered Servers | 2 | P2-004 | title |

### `scripting` (45 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `scripting/add-transact-sql-snippets` | Add Transact-SQL Snippets | 2 | P2-007 | outline |
| `scripting/associate-file-extensions-to-a-code-editor` | Associate File Extensions to a Code Editor | 1 | QE-001 | full |
| `scripting/automatic-matching-of-syntax-pairs` | Automatic Matching of Syntax Pairs | 1 | QE-002 | full |
| `scripting/bookmarks-f1-help` | Bookmarks F1 Help | 1 | QE-002 | full |
| `scripting/change-font-color-size-and-style` | Change Font Color, Size, and Style | 1 | QE-002 | full |
| `scripting/code-outlining` | Code outlining | 1 | QE-002 | full |
| `scripting/color-coding-in-query-editors` | Color Coding in Query Editors | 1 | QE-002 | full |
| `scripting/complete-transact-sql-snippets` | Complete Transact-SQL Snippets | 2 | P2-007 | title |
| `scripting/complete-word-intellisense` | Complete Word (IntelliSense) | 1 | QE-004 | full |
| `scripting/configure-editors-sql-server-management-studio` | Configure Editors (the reference app) | 1 | QE-002 | full |
| `scripting/configure-intellisense-sql-server-management-studio` | Configure IntelliSense (the reference app) | 1 | QE-004 | full |
| `scripting/database-engine-scripting` | Database Engine Scripting | 1 | OE-006, QE-003 | full |
| `scripting/drag-and-drop-text` | Drag and Drop Text | 1 | QE-002 | full |
| `scripting/edit-a-breakpoint-location` | Edit a Breakpoint Location | 2 | P2-006 | title |
| `scripting/find-and-replace` | Find and Replace | 2 | P2-006 | outline |
| `scripting/find-in-files` | Find in Files | 2 | P2-006 | title |
| `scripting/find-results-windows` | Find Results Windows | 2 | P2-006 | title |
| `scripting/generate-and-publish-scripts-wizard` | Generate Scripts Wizard | 1 | DLG-009, OE-006 | full |
| `scripting/generate-scripts-sql-server-management-studio` | Generate Scripts | 1 | DLG-009, OE-006 | full |
| `scripting/insert-surround-with-transact-sql-snippets` | Insert Surround-with Transact-SQL snippets | 2 | P2-007 | title |
| `scripting/insert-transact-sql-snippets` | Insert Transact-SQL Snippets | 2 | P2-007 | title |
| `scripting/intellisense-sql-server-management-studio` | IntelliSense (the reference app) | 1 | QE-004 | full |
| `scripting/manage-bookmarks` | Manage Bookmarks | 1 | QE-002 | full |
| `scripting/manage-code-formatting` | Manage Code Formatting | 1 | QE-002 | full |
| `scripting/manage-the-editor-and-view-mode` | Manage the Editor and View Mode | 1 | QE-001 | full |
| `scripting/navigate-code-and-text` | Navigate Code and Text | 1 | QE-002 | full |
| `scripting/objects-supported-by-the-generate-scripts-wizard` | Objects Supported by the Generate Scripts Wizard | 1 | DLG-009, OE-006 | full |
| `scripting/open-an-editor-sql-server-management-studio` | Open an Editor (the reference app) | 1 | QE-001 | full |
| `scripting/parameter-info-intellisense` | Parameter Info (IntelliSense) | 1 | QE-004 | full |
| `scripting/print-code-and-results` | Print Code and Results | 1 | QE-001 | full |
| `scripting/quick-info-intellisense` | Quick Info (IntelliSense) | 1 | QE-004 | full |
| `scripting/replace-in-files` | Replace in Files | 2 | P2-006 | title |
| `scripting/search-an-active-document-incrementally` | Search an Active Document Incrementally | 1 | QE-002 | full |
| `scripting/search-and-replace` | Search and Replace | 2 | P2-006 | title |
| `scripting/search-documents-interactively` | Search Documents Interactively | 2 | P2-006 | title |
| `scripting/search-documents-using-results-lists` | Search Documents Using Results Lists | 2 | P2-006 | title |
| `scripting/search-text-with-regular-expressions` | Search text with regular expressions | 2 | P2-006 | title |
| `scripting/spatial-results-window` | Spatial Results Window | out | — | title |
| `scripting/status-bar-database-engine-query-editor` | Status Bar (Database Engine Query Editor) | 1 | QE-007 | full |
| `scripting/transact-sql-code-snippets` | Transact-SQL Code Snippets | 2 | P2-007 | title |
| `scripting/transact-sql-syntax-supported-by-intellisense` | Transact-SQL Syntax Supported by IntelliSense | 1 | QE-004 | full |
| `scripting/troubleshooting-intellisense` | Identify issues with IntelliSense (the reference app) | 1 | QE-004 | full |
| `scripting/use-the-properties-window-in-management-studio` | Use the Properties Window in Management Studio | 1 | SH-008 | full |
| `scripting/view-spatial-data-in-object-explorer` | View Spatial Data in Object Explorer | out | — | title |
| `scripting/xml-editor-sql-server-management-studio` | XML Editor (the reference app) | out | — | title |

### `solution` (23 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `solution/add-an-existing-project-to-a-solution` | Add an Existing Project to a Solution | 2 | P2-005 | title |
| `solution/add-existing-items-to-a-project` | Add Existing Items to a Project | 2 | P2-005 | title |
| `solution/add-new-items-to-a-project` | Add New Items to a Project | 2 | P2-005 | title |
| `solution/associate-a-query-with-a-connection-in-a-project` | Associate a Query with a Connection in a Project | 2 | P2-005 | title |
| `solution/change-the-connection-associated-with-a-query` | Change the Connection Associated with a Query | 2 | P2-005 | title |
| `solution/change-the-default-location-for-projects` | Change the Default Location for Projects | 2 | P2-005 | title |
| `solution/close-a-solution` | Close a Solution | 2 | P2-005 | title |
| `solution/copy-items-in-a-solution` | Copy Items in a Solution | 2 | P2-005 | title |
| `solution/create-a-new-solution` | Create a New Solution | 2 | P2-005 | title |
| `solution/create-a-project` | Create a Project | 2 | P2-005 | title |
| `solution/delete-a-solution` | Delete a Solution | 2 | P2-005 | title |
| `solution/files-that-manage-solutions-and-projects` | Files That Manage Solutions and Projects | 2 | P2-005 | outline |
| `solution/manage-files-with-encoding` | Manage Files with Encoding | 1 | QE-001 | full |
| `solution/miscellaneous-files` | Miscellaneous Files | 2 | P2-005 | title |
| `solution/move-items-in-a-solution` | Move Items in a Solution | 2 | P2-005 | title |
| `solution/open-an-existing-solution` | Open an Existing Solution | 2 | P2-005 | title |
| `solution/projects-sql-server-management-studio` | Projects (the reference app) | 2 | P2-005 | title |
| `solution/remove-or-delete-an-item-or-project` | Remove or Delete an Item or Project | 2 | P2-005 | title |
| `solution/rename-solutions-and-project-items` | Rename Solutions and Project Items | 2 | P2-005 | title |
| `solution/solution-explorer` | Solution Explorer | 2 | P2-005 | outline |
| `solution/solutions-sql-server-management-studio` | Solutions (the reference app) | 2 | P2-005 | title |
| `solution/view-or-change-the-properties-of-a-connection-in-a-project` | View or Change the Properties of a Connection in a Project | 2 | P2-005 | title |
| `solution/view-project-properties` | View Project Properties | 2 | P2-005 | title |

### `ssms-21` (8 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `ssms-21/known-issues` | Known issues in the reference app | out | — | title |
| `ssms-21/release-history` | Release history for the reference app 21 Preview | out | — | title |
| `ssms-21/release-notes-21` | Release Notes for the reference app 21 Preview | out | — | title |
| `ssms-21/roadmap` | Roadmap for the reference app 21 Preview | out | — | title |
| `ssms-21/sign-in` | Sign in or switch user accounts in the reference app | out | — | title |
| `ssms-21/sign-in-access-multiple-accounts` | Access multiple accounts in the reference app | out | — | title |
| `ssms-21/system-requirements` | System requirements for the reference app 21 Preview | out | — | title |
| `ssms-21/user-permissions` | User permissions and the reference app | out | — | title |

### `template` (4 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `template/open-a-template` | Open a Template | 2 | P2-003 | title |
| `template/replace-template-parameters` | Replace Template Parameters | 2 | P2-003 | full |
| `template/template-explorer` | Template Explorer | 2 | P2-003 | outline |
| `template/templates-ssms` | Using templates in the reference app | 2 | P2-003 | full |

### `troubleshoot` (5 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `troubleshoot/enable-copying-find-replace-window` | Enable copying from find and replace window | 2 | P2-006 | title |
| `troubleshoot/get-full-memory-dump` | Get Full Memory Dump to troubleshoot the reference app | out | — | title |
| `troubleshoot/install-failed-requires-restart` | the reference app setup failed or requires restart | out | — | title |
| `troubleshoot/ssms-troubleshoot` | Advanced troubleshooting for the reference app | out | — | title |
| `troubleshoot/workaround-move-tabs` | Enable tabs to move without the reference app crash | 1 | SH-006 | full |

### `tutorials` (4 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `tutorials/import-export-settings` | Import and Export the reference app Settings | out | — (settings import) | title |
| `tutorials/scripting-ssms` | the reference app Script objects | 1 | OE-006, DLG-009, DLG-002 | full |
| `tutorials/ssms-configuration` | the reference app components and configuration | 1 | SH-001, SH-002, SH-006 | full |
| `tutorials/ssms-tricks` | Tips and tricks using the reference app | 1 | QE-002, OE-005 | full |

### `visual-db-tools` (137 pages)

| Page (`/ssms/…`) | Title | Phase | Spec | Read |
| --- | --- | --- | --- | --- |
| `visual-db-tools/add-columns-to-queries-visual-database-tools` | Add Columns to Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/add-derived-tables-to-queries-visual-database-tools` | Add Derived Tables to Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/add-new-rows-in-the-results-pane-visual-database-tools` | Add New Rows in the Results Pane | 1 | OE-007 | full |
| `visual-db-tools/add-related-tables-to-diagrams-visual-database-tools` | Add Related Tables to Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/add-tables-to-diagrams-visual-database-tools` | Add Tables to Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/add-tables-to-queries-visual-database-tools` | Add Tables to Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/add-text-annotations-to-diagrams-visual-database-tools` | Add Text Annotations to Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/arrange-tables-in-diagrams-visual-database-tools` | Arrange Tables in Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/autosize-selected-tables-in-diagrams-visual-database-tools` | Autosize Selected Tables in Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/change-the-font-color-size-and-style-in-diagrams-visual-database-tools` | Change the Font Color, Size, and Style in Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/clear-query-results-visual-database-tools` | Clear Query Results | out | — (diagram, query and view designers) | title |
| `visual-db-tools/collapse-groups-of-rows-visual-database-tools` | Collapse Groups of Rows | out | — (diagram, query and view designers) | title |
| `visual-db-tools/column-properties-visual-database-tools` | Column Properties | 1 | DLG-008 | full |
| `visual-db-tools/combine-conditions-when-and-has-precedence-visual-database-tools` | Combine Conditions When AND Has Precedence | out | — (diagram, query and view designers) | title |
| `visual-db-tools/combine-conditions-when-or-has-precedence-visual-database-tools` | Combine Conditions When OR Has Precedence | out | — (diagram, query and view designers) | title |
| `visual-db-tools/conventions-combine-search-conditions-in-criteria-pane-visual-db-tools` | Conventions for Combining Search Conditions in the Criteria Pane | out | — (diagram, query and view designers) | title |
| `visual-db-tools/copy-an-image-of-a-database-diagram-to-the-clipboard-visual-database-tools` | Copy an Image of a Database Diagram to the Clipboard | out | — (diagram, query and view designers) | title |
| `visual-db-tools/copy-queries-visual-database-tools` | Copy Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/copy-query-results-visual-database-tools` | Copy Query Results | out | — (diagram, query and view designers) | title |
| `visual-db-tools/copy-tables-from-one-database-diagrams-to-another-visual-database-tools` | Copy Tables from One Database Diagrams to Another | out | — (diagram, query and view designers) | title |
| `visual-db-tools/count-rows-in-a-table-visual-database-tools` | Count Rows in a Table | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-a-new-database-diagram-visual-database-tools` | Create a New Database Diagram | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-column-aliases-visual-database-tools` | Create Column Aliases | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-delete-queries-visual-database-tools` | Create Delete Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-full-text-search-queries-visual-database-tools` | Create Full-Text Search Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-insert-results-queries-visual-database-tools` | Create Insert Results Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-insert-values-queries-visual-database-tools` | Create Insert Values Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-make-table-queries-visual-database-tools` | Create Make Table Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-outer-joins-visual-database-tools` | Create Outer Joins | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-queries-using-something-besides-a-table-visual-database-tools` | Create Queries using Something Besides a Table | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-queries-visual-database-tools` | Create Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-queries-with-unnamed-parameters-visual-database-tools` | Create Queries with Unnamed Parameters | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-relationships-between-tables-on-a-diagram-visual-database-tools` | Create Relationships Between Tables on a Diagram | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-self-joins-automatically-visual-database-tools` | Create Self-Joins Automatically | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-self-joins-manually-visual-database-tools` | Create Self-Joins Manually | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-subqueries-visual-database-tools` | Create Subqueries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-table-aliases-visual-database-tools` | Create Table Aliases | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-union-queries-visual-database-tools` | Create UNION Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/create-update-queries-visual-database-tools` | Create Update Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/criteria-pane-visual-database-tools` | Criteria Pane | out | — (diagram, query and view designers) | title |
| `visual-db-tools/customize-the-amount-of-information-displayed-in-diagrams-visual-database-tools` | Customize the Amount of Information Displayed in Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/delete-a-database-diagram-visual-database-tools` | Delete a Database Diagram | out | — (diagram, query and view designers) | title |
| `visual-db-tools/delete-queries-visual-database-tools` | Delete Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/delete-rows-in-the-results-pane-visual-database-tools` | Delete Rows in the Results Pane | 1 | OE-007 | full |
| `visual-db-tools/design-database-diagrams-visual-database-tools` | Design Database Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/design-queries-and-views-how-to-topics-visual-database-tools` | Design Queries and Views How-to Topics | out | — (diagram, query and view designers) | title |
| `visual-db-tools/design-tables-visual-database-tools` | Create and Update Tables | 1 | DLG-008 | full |
| `visual-db-tools/development-test-and-production-databases-visual-database-tools` | Development, Test, and Production Databases | out | — (diagram, query and view designers) | title |
| `visual-db-tools/diagram-pane-visual-database-tools` | Diagram Pane | out | — (diagram, query and view designers) | title |
| `visual-db-tools/discard-changes-made-to-queries-visual-database-tools` | Discard Changes Made to Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/display-query-and-view-designer-panes-visual-database-tools` | Display Query and View Designer Panes | out | — (diagram, query and view designers) | title |
| `visual-db-tools/draw-reflexive-relationships-visual-database-tools` | Draw Reflexive Relationships | out | — (diagram, query and view designers) | title |
| `visual-db-tools/edit-rows-in-the-results-pane-visual-database-tools` | Edit Rows in the Results Pane | 1 | OE-007 | full |
| `visual-db-tools/exclude-duplicate-rows-visual-database-tools` | Exclude Duplicate Rows | out | — (diagram, query and view designers) | title |
| `visual-db-tools/group-rows-in-query-results-visual-database-tools` | Group Rows in Query Results | out | — (diagram, query and view designers) | title |
| `visual-db-tools/how-the-query-and-view-designer-represents-joins-visual-database-tools` | How the Query and View Designer Represents Joins | out | — (diagram, query and view designers) | title |
| `visual-db-tools/include-or-exclude-rows-visual-database-tools` | Include or Exclude Rows | out | — (diagram, query and view designers) | title |
| `visual-db-tools/join-tables-automatically-visual-database-tools` | Join Tables Automatically | out | — (diagram, query and view designers) | title |
| `visual-db-tools/join-tables-manually-visual-database-tools` | Join Tables Manually | out | — (diagram, query and view designers) | title |
| `visual-db-tools/join-tables-on-multiple-columns-visual-database-tools` | Join Tables on Multiple Columns | out | — (diagram, query and view designers) | title |
| `visual-db-tools/map-many-to-many-relationships-visual-database-tools` | Map Many-to-Many Relationships | out | — (diagram, query and view designers) | title |
| `visual-db-tools/modify-join-operators-visual-database-tools` | Modify Join Operators | out | — (diagram, query and view designers) | title |
| `visual-db-tools/modify-queries-visual-database-tools` | Modify Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/multiuser-environments-visual-database-tools` | Multiuser Environments | out | — (diagram, query and view designers) | title |
| `visual-db-tools/navigate-in-database-diagram-designer-visual-database-tools` | Navigate in Database Diagram Designer | out | — (diagram, query and view designers) | title |
| `visual-db-tools/navigate-in-the-query-and-view-designer-visual-database-tools` | Navigate in the Query and View Designer | out | — (diagram, query and view designers) | title |
| `visual-db-tools/object-already-exists` | Object Already Exists | out | — (diagram, query and view designers) | title |
| `visual-db-tools/open-database-diagram-designer-visual-database-tools` | Open Database Diagram Designer | out | — (diagram, query and view designers) | title |
| `visual-db-tools/open-database-diagrams-visual-database-tools` | Open Database Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/open-queries-visual-database-tools` | Open Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/open-the-query-and-view-designer-visual-database-tools` | Open the Query and View Designer | out | — (diagram, query and view designers) | title |
| `visual-db-tools/parameter-queries-visual-database-tools` | Parameter Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/perform-basic-operations-with-queries-visual-database-tools` | Perform Basic Operations with Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/permissions-and-visual-database-tools-visual-database-tools` | Permissions and Visual Database Tools | out | — (diagram, query and view designers) | title |
| `visual-db-tools/print-query-results-visual-database-tools` | Print Query Results | out | — (diagram, query and view designers) | title |
| `visual-db-tools/query-and-view-designer-tools-visual-database-tools` | Query and View Designer Tools | out | — (diagram, query and view designers) | title |
| `visual-db-tools/query-properties-visual-database-tools` | Query Properties | out | — (diagram, query and view designers) | title |
| `visual-db-tools/query-with-joins-visual-database-tools` | Query with Joins | out | — (diagram, query and view designers) | title |
| `visual-db-tools/query-with-parameters-visual-database-tools` | Query with Parameters | out | — (diagram, query and view designers) | title |
| `visual-db-tools/reconcile-a-database-diagram-with-a-modified-database-visual-database-tools` | Reconcile a Database Diagram with a Modified Database | out | — (diagram, query and view designers) | title |
| `visual-db-tools/reconcile-changes-made-by-multiple-users-visual-database-tools` | Reconcile Changes Made by Multiple Users | out | — (diagram, query and view designers) | title |
| `visual-db-tools/remove-columns-from-queries-visual-database-tools` | Remove Columns from Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/remove-columns-from-query-results-visual-database-tools` | Remove Columns from Query Results | out | — (diagram, query and view designers) | title |
| `visual-db-tools/remove-joins-visual-database-tools` | Remove Joins | out | — (diagram, query and view designers) | title |
| `visual-db-tools/remove-tables-from-database-diagrams-visual-database-tools` | Remove Tables from Database Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/remove-tables-from-queries-visual-database-tools` | Remove Tables from Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/rename-queries-visual-database-tools` | Rename Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/reorder-output-columns-visual-database-tools` | Reorder Output Columns | out | — (diagram, query and view designers) | title |
| `visual-db-tools/results-pane-visual-database-tools` | Results Pane | 1 | OE-007 | full |
| `visual-db-tools/rules-for-entering-search-values-visual-database-tools` | Rules for Entering Search Values | out | — (diagram, query and view designers) | title |
| `visual-db-tools/rules-for-updating-results-visual-database-tools` | Rules for Updating Results | 1 | OE-007 | full |
| `visual-db-tools/run-queries-visual-database-tools` | Run Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/save-database-diagrams-visual-database-tools` | Save Database Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/save-queries-visual-database-tools` | Save Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/save-selected-tables-on-a-diagram-visual-database-tools` | Save Selected Tables on a Diagram | out | — (diagram, query and view designers) | title |
| `visual-db-tools/select-rows-that-do-not-match-a-value-visual-database-tools` | Select Rows That Do Not Match a Value | out | — (diagram, query and view designers) | title |
| `visual-db-tools/set-up-database-diagram-designer-visual-database-tools` | Set Up Database Diagram Designer | out | — (diagram, query and view designers) | title |
| `visual-db-tools/show-column-names-in-the-diagram-pane-visual-database-tools` | Show Column Names in the Diagram Pane | out | — (diagram, query and view designers) | title |
| `visual-db-tools/show-diagram-properties-visual-database-tools` | Show Diagram Properties | out | — (diagram, query and view designers) | title |
| `visual-db-tools/show-query-properties-visual-database-tools` | Show Query Properties | out | — (diagram, query and view designers) | title |
| `visual-db-tools/sort-and-group-query-results-visual-database-tools` | Sort and Group Query Results | out | — (diagram, query and view designers) | title |
| `visual-db-tools/sort-in-ascending-or-descending-order-visual-database-tools` | Sort in Ascending or Descending Order | out | — (diagram, query and view designers) | title |
| `visual-db-tools/sort-multiple-columns-in-queries-visual-database-tools` | Sort Multiple Columns in Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/sort-rows-visual-database-tools` | Sort Rows | out | — (diagram, query and view designers) | title |
| `visual-db-tools/sort-with-order-by-visual-database-tools` | Sort with ORDER BY | out | — (diagram, query and view designers) | title |
| `visual-db-tools/specify-conditions-for-groups-visual-database-tools` | Specify Conditions for Groups | out | — (diagram, query and view designers) | title |
| `visual-db-tools/specify-multiple-search-conditions-for-multiple-columns-visual-database-tools` | Specify Multiple Search Conditions for Multiple Columns | out | — (diagram, query and view designers) | title |
| `visual-db-tools/specify-multiple-search-conditions-for-one-column-visual-database-tools` | Specify Multiple Search Conditions for One Column | out | — (diagram, query and view designers) | title |
| `visual-db-tools/specify-search-conditions-visual-database-tools` | Specify Search Conditions | out | — (diagram, query and view designers) | title |
| `visual-db-tools/specify-search-criteria-visual-database-tools` | Specify Search Criteria | out | — (diagram, query and view designers) | title |
| `visual-db-tools/specify-the-top-clause-in-queries-visual-database-tools` | Specify the TOP Clause in Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/sql-editor-visual-database-tools` | SQL Editor | out | — (diagram, query and view designers) | title |
| `visual-db-tools/sql-pane-visual-database-tools` | SQL Pane | out | — (diagram, query and view designers) | title |
| `visual-db-tools/stop-a-query-visual-database-tools` | Stop a Query | out | — (diagram, query and view designers) | title |
| `visual-db-tools/summarize-or-aggregate-values-for-all-rows-in-a-table-visual-database-tools` | Summarize or Aggregate Values for All Rows in a Table | out | — (diagram, query and view designers) | title |
| `visual-db-tools/summarize-or-aggregate-values-using-custom-expressions-visual-database-tools` | Summarize or Aggregate Values Using Custom Expressions | out | — (diagram, query and view designers) | title |
| `visual-db-tools/summarize-query-results-visual-database-tools` | Summarize Query Results | out | — (diagram, query and view designers) | title |
| `visual-db-tools/supported-query-types-visual-database-tools` | Supported Query Types | out | — (diagram, query and view designers) | title |
| `visual-db-tools/table-properties-visual-database-tools` | Table Properties | 1 | DLG-008 | full |
| `visual-db-tools/table-valued-object-column-properties-visual-database-tools` | Table-Valued Object (Column) Properties | out | — (diagram, query and view designers) | title |
| `visual-db-tools/table-valued-object-properties-visual-database-tools` | Table-Valued Object Properties | out | — (diagram, query and view designers) | title |
| `visual-db-tools/types-of-queries-visual-database-tools` | Types of Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/understand-database-diagram-ownership-visual-database-tools` | Understand Database Diagram Ownership | out | — (diagram, query and view designers) | title |
| `visual-db-tools/upgrade-database-diagrams-from-previous-editions-visual-database-tools` | Upgrade Database Diagrams from Previous Editions | out | — (diagram, query and view designers) | title |
| `visual-db-tools/use-having-and-where-clauses-in-the-same-query-visual-database-tools` | Use HAVING and WHERE clauses in the same query | out | — (diagram, query and view designers) | title |
| `visual-db-tools/use-the-query-and-view-designer-with-international-data-visual-database-tools` | Use the Query and View Designer with International Data | out | — (diagram, query and view designers) | title |
| `visual-db-tools/verify-queries-visual-database-tools` | Verify Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/view-join-properties-visual-database-tools` | View Join Properties | out | — (diagram, query and view designers) | title |
| `visual-db-tools/visual-database-tool-designers` | Visual Database Tool Designers | out | — (diagram, query and view designers) | title |
| `visual-db-tools/visual-database-tools` | Visual Database Tools | out | — (diagram, query and view designers) | title |
| `visual-db-tools/visual-database-tools-f1-help` | Visual Database Tools F1 Help | out | — (diagram, query and view designers) | title |
| `visual-db-tools/walkthrough-adding-and-changing-a-database-diagram` | Adding and Changing a Database Diagram | out | — (diagram, query and view designers) | title |
| `visual-db-tools/work-with-columns-in-aggregate-queries-visual-database-tools` | Work with Columns in Aggregate Queries | out | — (diagram, query and view designers) | title |
| `visual-db-tools/work-with-data-in-the-results-pane-visual-database-tools` | Work with Data in the Results Pane | 1 | OE-007 | full |
| `visual-db-tools/work-with-database-diagrams-visual-database-tools` | Work with Database Diagrams | out | — (diagram, query and view designers) | title |
| `visual-db-tools/work-with-diagram-layout-visual-database-tools` | Work with Diagram Layout | out | — (diagram, query and view designers) | title |
| `visual-db-tools/work-with-tables-in-database-diagram-visual-database-tools` | Work with Tables in Database Diagram | out | — (diagram, query and view designers) | title |

## Pages outside `docs/ssms`

Same repository and commit. URL prefix `https://learn.microsoft.com/sql/`.

| Page | Phase | Spec | Read |
| --- | --- | --- | --- |
| `database-engine/configure-windows/server-properties-general-page` | 1 | DLG-003 | full |
| `database-engine/configure-windows/server-properties-memory-page` | 1 | DLG-003 | full |
| `database-engine/configure-windows/server-properties-processors-page` | 1 | DLG-003 | full |
| `database-engine/configure-windows/server-properties-security-page` | 1 | DLG-003 | full |
| `database-engine/configure-windows/server-properties-connections-page` | 1 | DLG-003, QE-008 | full |
| `database-engine/configure-windows/server-properties-database-settings-page` | 1 | DLG-003 | full |
| `database-engine/configure-windows/server-properties-advanced-page` | 1 | DLG-003 | full |
| `database-engine/configure-windows/server-properties-misc-server-settings-page` | 1 | DLG-003 (page removed in v22) | full |
| `relational-databases/databases/create-a-database` | 1 | DLG-005 | full |
| `relational-databases/databases/database-properties-general-page` | 1 | DLG-004 | full |
| `relational-databases/databases/database-properties-files-page` | 1 | DLG-004, DLG-005 | full |
| `relational-databases/databases/database-properties-filegroups-page` | 1 | DLG-004 | full |
| `relational-databases/databases/database-properties-options-page` | 1 | DLG-004 | full |
| `relational-databases/databases/database-properties-changetracking-page` | 1 | DLG-004 | full |
| `relational-databases/databases/database-properties-query-store-page` | 2 | P2-015 | title |
| `relational-databases/tables/table-properties-ssms` | 1 | DLG-006 | full |
| `relational-databases/tables/create-tables-database-engine` | 1 | DLG-008 | full |
| `relational-databases/security/authentication-access/create-a-login` | 1 | DLG-007 | full |
| `relational-databases/security/permissions-or-securables-page` | 1 | DLG-007 | full |
| `tools/sqlcmd/edit-sqlcmd-scripts-query-editor` | 2 | P2-008 | outline |
| `relational-databases/backup-restore/back-up-database-general-page` | 2 | P2-011 | outline |
| `relational-databases/backup-restore/back-up-database-media-options-page` | 2 | P2-011 | outline |
| `relational-databases/backup-restore/back-up-database-backup-options-page` | 2 | P2-011 | outline |
| `relational-databases/backup-restore/restore-database-general-page` | 2 | P2-012 | outline |
| `relational-databases/backup-restore/restore-database-files-page` | 2 | P2-012 | outline |
| `relational-databases/backup-restore/restore-database-options-page` | 2 | P2-012 | outline |
| `relational-databases/performance-monitor/activity-monitor` | 2 | P2-002 | full |
| `relational-databases/import-export/import-flat-file-wizard` | 2 | P2-009 | full |
| `relational-databases/extended-events/use-the-ssms-xe-profiler` | 2 | P2-014 | full |
| `relational-databases/extended-events/advanced-viewing-of-target-data-from-extended-events-in-sql-server` | 2 | P2-014 | full |
| `relational-databases/performance/display-the-estimated-execution-plan` | 2 | P2-001 | full |
| `relational-databases/performance/display-an-actual-execution-plan` | 2 | P2-001 | full |
| `relational-databases/performance/compare-execution-plans` | 2 | P2-001 | outline |
| `relational-databases/performance/monitoring-performance-by-using-the-query-store` | 2 | P2-015 | outline |

### Import and Export Wizard (`integration-services/import-export-data/`)

| Page | Phase | Spec | Read |
| --- | --- | --- | --- |
| `choose-a-data-source-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `choose-a-destination-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `column-conversion-details-dialog-box-sql-server-import-and-export-wizard` | 2 | P2-010 | title |
| `column-mappings-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `complete-the-wizard-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `configure-flat-file-destination-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `connect-to-a-flat-file-data-source-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `connect-to-a-mysql-data-source-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `connect-to-a-postgresql-data-source-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `connect-to-a-sql-server-data-source-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `connect-to-an-access-data-source-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `connect-to-an-excel-data-source-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `connect-to-an-odbc-data-source-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `connect-to-an-oracle-data-source-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `connect-to-azure-blob-storage-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `connect-to-data-sources-with-the-sql-server-import-and-export-wizard` | 2 | P2-010 | title |
| `convert-types-without-conversion-checking-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `create-database-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `create-table-sql-statement-sql-server-import-and-export-wizard` | 2 | P2-010 | title |
| `data-type-mapping-in-the-sql-server-import-and-export-wizard` | 2 | P2-010 | title |
| `get-started-with-this-simple-example-of-the-import-and-export-wizard` | 2 | P2-010 | title |
| `import-and-export-data-with-the-sql-server-import-and-export-wizard` | 2 | P2-010 | title |
| `performing-operation-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `preview-data-dialog-box-sql-server-import-and-export-wizard` | 2 | P2-010 | title |
| `provide-a-source-query-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `review-data-type-mapping-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `save-and-run-package-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `save-ssis-package-sql-server-import-and-export-wizard` | out | — (other providers, packages) | title |
| `select-source-tables-and-views-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `specify-table-copy-or-query-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `start-the-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `steps-in-the-sql-server-import-and-export-wizard` | 2 | P2-010 | full |
| `welcome-to-sql-server-import-and-export-wizard` | 2 | P2-010 | full |

## Live site (version 22)

Downloaded to `research/live/` (text) and `research/live/media/` (images).

| URL (`https://learn.microsoft.com/en-us/…`) | Used for | Spec | Read |
| --- | --- | --- | --- |
| `ssms/release-notes-22` | v22 changes throughout | many | full |
| `ssms/sql-server-management-studio-keyboard-shortcuts` | v22 shortcut table | SH-007 | full |
| `ssms/quickstarts/ssms-connect-query-sql-server` | modern and classic dialog fields | DLG-001, P2-017 | full |
| `ssms/quickstarts/ssms-connect` | certificate prompts | DLG-001 | full |
| `ssms/quickstarts/work-with-query-results` | destinations, options, save formats | QE-006, RS-002, RS-003, DLG-010 | full |
| `ssms/rename-tabs` | Rename Tab | QE-001, SH-006 | full |
| `ssms/scripting/format-t-sql` | SQL formatter | P2-018, SH-002 | full |
| `ssms/scripting/sqlcmd-scripts-query-editor` | SQLCMD (same content as repository page) | P2-008 | full |
| `ssms/connection-pooling-sql-server-management-studio` | pooling, Close Idle SQL Connections | OE-001, SH-002 | full |
| `ssms/presenter-mode` | presenter mode | SH-001, SH-002 | full |
| `ssms/components-features` | component list | README | full |
| `ssms/faq` | general | — | full |
| `ssms/f1-help/database-engine-query-editor-sql-server-management-studio` | v22 editor page (unchanged) | QE-001, SH-004 | full |
| `ssms/f1-help/connect-to-server-login-page-database-engine` | v22 login page (unchanged) | DLG-001 | full |
| `ssms/f1-help/connect-to-server-connection-properties-page-database-engine` | v22 page (unchanged) | DLG-001 | full |
| `ssms/server-properties/server-properties-window` | v22 server properties | DLG-003 | full |
| `ssms/server-properties/general-page` | v22 | DLG-003 | full |
| `ssms/server-properties/memory-page` | v22 | DLG-003 | full |
| `ssms/server-properties/processors-page` | v22 | DLG-003 | full |
| `ssms/server-properties/security-page` | v22 | DLG-003 | full |
| `ssms/server-properties/connections-page` | v22 | DLG-003 | full |
| `ssms/server-properties/database-settings-page` | v22 | DLG-003 | full |
| `ssms/server-properties/advanced-page` | v22 | DLG-003 | full |
| `ssms/server-properties/permissions-page` | v22 | DLG-003 | full |

Live pages missing from the snapshot that were **not** downloaded: Copilot and AI pages, the
query hint tool, install pages, migration guides, database DevOps and schema compare (all out of
scope), the cloud quickstarts, and release notes for older versions.

## Screenshots (`research/screenshots/`)

Version 22 images supplied by the project owner. For animations only the first frame was
inspected.

| File | Used in |
| --- | --- |
| `11548_sql-server-management-studio-22-download-install-and-configure-16.webp` | OE-002, OE-004 (Indexes menu) |
| `Anonymized connection dialog reset button GIF.gif` | P2-017 (Reset) |
| `Connection.gif` | P2-017 |
| `Grid Results and GitHub Copilot.png` | QE-002, QE-007, RS-001 (Copilot pane out of scope) |
| `Intellisense.png` | QE-004 |
| `Query Hint Recommendation tool start gif.gif` | — (out of scope) |
| `Query Hint Recommendation tool.png` | — (out of scope) |
| `QueryPlanXML.png` | P2-001 (plan XML view) |
| `Zoom results grid GIF.gif` | RS-001 |
| `color-theme-options.png` | SH-001, QE-002, QE-007 (themes, margin bar, status bar) |
| `git menu option.png` | SH-002 (top-level menus), OE-002, P2-013 |
| `help menu option.png` | SH-002 (Help menu, complete) |
| `horizontal-connection-dialog.png` | P2-017 |
| `image_0005.png` | SH-001, SH-002 (Tools menu, partial; Theme submenu) |
| `image_0006.png` | SH-003, SH-004 (toolbars) |
| `object-explorer.png` | OE-001 (toolbar), OE-004 (database menu, Tasks) |
| `results grid focus editor scroll.gif` | QE-007, RS-001 |
| `screenshot_20261116_004745.png` | SH-001, SH-005, QE-002, QE-007 |
| `screenshot_20261116_004754.png` | QE-001, QE-007 |
| `screenshot_20261116_004803.png` | QE-002, RS-004 (Messages) |
| `solution-explorer.png` | P2-005 |
| `sql-server-management-studio-22-preview-008.png` | DLG-010 (Environment ▸ General) |
| `sql-server-table-output-of-xml-data.png` | RS-001 (XML cell links) |
| `ssms-connection-error-certificate-chain.png` | DLG-001, DLG-002 |
| `ssms-import-settings.png` | — (settings import, out of scope) |
| `ssms-prompt-trust-server-certificate.png` | DLG-001 |
| `ssms.png` | SH-001, SH-003, SH-004, OE-002 |
| `tab context menu.png` | SH-006, QE-001 (tab menu, partial) |
| `unified-settings.gif` | DLG-010, SH-005 |
| `vertical-connection-dialog.png` | P2-017 |

**What the screenshots did not show** was captured directly from the running version 22.12 on
16–17 Nov 2026: every menu, all Object Explorer context menus, the editor, tab, grid and
Messages context menus, and the Options and Query Options pages (see "Reference captures"
below).

## Known gaps

- **Query Results option pages** and the **Query Options ▸ Advanced/ANSI** pages: resolved by
  capture (`reference-captures/options.md`).
- **Menus**: resolved by capture (`reference-captures/menus.md`, `context-menus.md`).
- **Table Designer sub-dialogs**: captured (`reference-captures/table-designer.md`); behavior
  after Save remains open (OQ-021).

## Reference captures

Direct observation of the reference app, version 22.12 (build 22.12.12405.243), English UI,
1920×1080 at 100 %, SQL Server 2025 Developer test instance, 16–17 Nov 2026. Screenshots are kept
locally in `research/captures/` (git-ignored); the transcriptions are committed.

| File | Captures | Specs |
| --- | --- | --- |
| `reference-captures/menus.md` | M-* (all menus and submenus, two contexts) | SH-002, SH-007, SH-001 |
| `reference-captures/context-menus.md` | C-* (Object Explorer nodes, editor, tab), TB-OE, OE-TREE-*, SHELL-QE-OPEN | OE-001, OE-002, OE-004, OE-006, SH-006, QE-001, QE-007, P2-013, P2-014, P2-016 |
| `reference-captures/options.md` | O-* (unified settings pages), D-QUERYOPTIONS | DLG-010, QE-008, QE-002, QE-004, RS-002, RS-003, P2-018 |
| `reference-captures/results-grid.md` | G-* (grid, clipboard, messages, text, file, save dialog) | RS-001…RS-004, QE-003, QE-006, QE-007 |
| `reference-captures/table-designer.md` | T-* | DLG-008 |
| `reference-captures/dialogs.md` | D-CONNECT-*, D-FRAME, D-*PROPS, D-NEWDB, D-GENSCRIPTS, D-ABOUT | DLG-001…DLG-009, P2-017, SH-002 |
| `reference-captures/messages.md` | MSG-* | DLG-001, QE-001, DLG-002, OE-004 |
